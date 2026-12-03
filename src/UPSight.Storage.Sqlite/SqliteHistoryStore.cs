// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Data.Sqlite;
using UPSight.Core.History;
using UPSight.Core.Monitoring;
using UPSight.Core.Protocol;

namespace UPSight.Storage.Sqlite;

/// <summary>
/// The history in a SQLite file: <c>samples</c> (every reading), <c>samples_1min</c> (per-minute
/// min / average / max) and <c>events</c> (state changes). Times are stored as Unix milliseconds (UTC).
/// </summary>
/// <remarks>
/// One connection, used by one operation at a time. The work runs on the thread pool, so callers on
/// the UI thread do not wait for the disk.
/// </remarks>
public sealed class SqliteHistoryStore : IHistoryStore, IDisposable
{
    // Bump it when the schema changes, and upgrade older files in Initialize.
    internal const int SchemaVersion = 1;

    private const long MinuteMs = 60_000;

    private const string CreateSchemaSql = """
        CREATE TABLE samples (
            at            INTEGER PRIMARY KEY,
            state         INTEGER NOT NULL,
            input_v       REAL,
            input_fault_v REAL,
            output_v      REAL,
            load          INTEGER,
            frequency     REAL,
            battery_v     REAL,
            temperature   REAL,
            flags         INTEGER
        );
        CREATE TABLE samples_1min (
            minute          INTEGER PRIMARY KEY,
            count           INTEGER NOT NULL,
            input_v_min     REAL, input_v_avg     REAL, input_v_max     REAL,
            output_v_min    REAL, output_v_avg    REAL, output_v_max    REAL,
            load_min        REAL, load_avg        REAL, load_max        REAL,
            frequency_min   REAL, frequency_avg   REAL, frequency_max   REAL,
            battery_v_min   REAL, battery_v_avg   REAL, battery_v_max   REAL,
            temperature_min REAL, temperature_avg REAL, temperature_max REAL
        );
        CREATE TABLE events (
            id         INTEGER PRIMARY KEY,
            at         INTEGER NOT NULL,
            from_state INTEGER NOT NULL,
            to_state   INTEGER NOT NULL
        );
        CREATE INDEX events_at ON events (at);
        """;

    private const string InsertSampleSql = """
        INSERT OR REPLACE INTO samples
            (at, state, input_v, input_fault_v, output_v, load, frequency, battery_v, temperature, flags)
        VALUES ($at, $state, $input_v, $input_fault_v, $output_v, $load, $frequency, $battery_v, $temperature, $flags)
        """;

    private const string InsertEventSql = "INSERT INTO events (at, from_state, to_state) VALUES ($at, $from, $to)";

    // Recomputes whole minutes from the readings, so a minute written in two batches comes out right.
    private const string RollUpSql = """
        INSERT OR REPLACE INTO samples_1min
        SELECT at / 60000 * 60000, COUNT(*),
            MIN(input_v),     AVG(input_v),     MAX(input_v),
            MIN(output_v),    AVG(output_v),    MAX(output_v),
            MIN(load),        AVG(load),        MAX(load),
            MIN(frequency),   AVG(frequency),   MAX(frequency),
            MIN(battery_v),   AVG(battery_v),   MAX(battery_v),
            MIN(temperature), AVG(temperature), MAX(temperature)
        FROM samples
        WHERE at >= $from AND at < $to
        GROUP BY at / 60000
        """;

    private const string PruneSql = """
        DELETE FROM samples WHERE at < $samples;
        DELETE FROM samples_1min WHERE minute < $minutes;
        """;

    private const string SelectSamplesSql = """
        SELECT at, state, input_v, input_fault_v, output_v, load, frequency, battery_v, temperature, flags
        FROM samples
        WHERE at >= $from AND at < $to
        ORDER BY at
        """;

    private const string SelectMinutesSql = """
        SELECT minute, count,
            input_v_min,     input_v_avg,     input_v_max,
            output_v_min,    output_v_avg,    output_v_max,
            load_min,        load_avg,        load_max,
            frequency_min,   frequency_avg,   frequency_max,
            battery_v_min,   battery_v_avg,   battery_v_max,
            temperature_min, temperature_avg, temperature_max
        FROM samples_1min
        WHERE minute >= $from AND minute < $to
        ORDER BY minute
        """;

    private const string SelectEventsSql = """
        SELECT at, from_state, to_state FROM
            (SELECT at, from_state, to_state FROM events WHERE at < $from ORDER BY at DESC LIMIT 1)
        UNION ALL
        SELECT at, from_state, to_state FROM events WHERE at >= $from AND at < $to
        ORDER BY at
        """;

    private readonly SqliteConnection _connection;

    // Not disposed: it has no wait handle, and a late caller must still get ObjectDisposedException.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _disposed;

    /// <summary>Opens the database file, creating it (but not its folder) if needed.</summary>
    /// <exception cref="SqliteException">The file cannot be opened, or is not a database.</exception>
    /// <exception cref="NotSupportedException">The file comes from a newer version of UPSight.</exception>
    public SqliteHistoryStore(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        SqliteConnectionStringBuilder builder = new()
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false, // one long-lived connection; also lets the file go as soon as it closes
        };
        _connection = new SqliteConnection(builder.ToString());
        try
        {
            _connection.Open();
            Initialize();
        }
        catch
        {
            _connection.Dispose();
            throw;
        }
    }

    public Task AppendAsync(IReadOnlyList<UpsSample> samples, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(samples);
        return samples.Count == 0 ? Task.CompletedTask : RunAsync(() => Append(samples), cancellationToken);
    }

    public Task PruneAsync(DateTimeOffset now, HistoryRetention retention, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(retention);
        return RunAsync(
            () =>
            {
                using SqliteCommand prune = Command(PruneSql);
                prune.Parameters.AddWithValue("$samples", (now - retention.Samples).ToUnixTimeMilliseconds());
                prune.Parameters.AddWithValue("$minutes", (now - retention.Minutes).ToUnixTimeMilliseconds());
                prune.ExecuteNonQuery();
            },
            cancellationToken);
    }

    public Task<IReadOnlyList<HistorySample>> ReadSamplesAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        RunAsync(() => Read(SelectSamplesSql, from, to, ReadSample), cancellationToken);

    public Task<IReadOnlyList<MinuteSummary>> ReadMinutesAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        RunAsync(() => Read(SelectMinutesSql, from, to, ReadMinute), cancellationToken);

    public Task<IReadOnlyList<HistoryEvent>> ReadEventsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        RunAsync(() => Read(SelectEventsSql, from, to, ReadEvent), cancellationToken);

    /// <summary>Closes the file, after the operation in progress (if any).</summary>
    public void Dispose()
    {
        _gate.Wait();
        try
        {
            if (!_disposed)
            {
                _disposed = true;
                _connection.Dispose();
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private void Initialize()
    {
        // WAL: readers (the charts) do not block the writer. NORMAL is safe with WAL: an app crash
        // loses nothing, only a power loss of the PC itself can lose the last commits.
        Execute("PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL;");

        using SqliteCommand version = Command("PRAGMA user_version");
        long current = (long)version.ExecuteScalar()!;
        if (current > SchemaVersion)
        {
            throw new NotSupportedException(
                $"The history file is from a newer UPSight (schema {current}, this version reads {SchemaVersion}).");
        }

        if (current == 0)
        {
            using SqliteTransaction transaction = _connection.BeginTransaction();
            Execute(CreateSchemaSql + $"PRAGMA user_version = {SchemaVersion};", transaction);
            transaction.Commit();
        }
    }

    private void Append(IReadOnlyList<UpsSample> samples)
    {
        using SqliteTransaction transaction = _connection.BeginTransaction();

        using SqliteCommand insert = Command(InsertSampleSql, transaction);
        SqliteParameter at = insert.Parameters.Add("$at", SqliteType.Integer);
        SqliteParameter state = insert.Parameters.Add("$state", SqliteType.Integer);
        SqliteParameter inputVoltage = insert.Parameters.Add("$input_v", SqliteType.Real);
        SqliteParameter inputFaultVoltage = insert.Parameters.Add("$input_fault_v", SqliteType.Real);
        SqliteParameter outputVoltage = insert.Parameters.Add("$output_v", SqliteType.Real);
        SqliteParameter load = insert.Parameters.Add("$load", SqliteType.Integer);
        SqliteParameter frequency = insert.Parameters.Add("$frequency", SqliteType.Real);
        SqliteParameter batteryVoltage = insert.Parameters.Add("$battery_v", SqliteType.Real);
        SqliteParameter temperature = insert.Parameters.Add("$temperature", SqliteType.Real);
        SqliteParameter flags = insert.Parameters.Add("$flags", SqliteType.Integer);

        using SqliteCommand insertEvent = Command(InsertEventSql, transaction);
        SqliteParameter eventAt = insertEvent.Parameters.Add("$at", SqliteType.Integer);
        SqliteParameter eventFrom = insertEvent.Parameters.Add("$from", SqliteType.Integer);
        SqliteParameter eventTo = insertEvent.Parameters.Add("$to", SqliteType.Integer);

        long first = long.MaxValue;
        long last = long.MinValue;
        foreach (UpsSample sample in samples)
        {
            long ms = sample.At.ToUnixTimeMilliseconds();
            first = Math.Min(first, ms);
            last = Math.Max(last, ms);

            UpsStatus? status = sample.Status;
            at.Value = ms;
            state.Value = (int)sample.State;
            inputVoltage.Value = Value(status?.InputVoltage);
            inputFaultVoltage.Value = Value(status?.InputFaultVoltage);
            outputVoltage.Value = Value(status?.OutputVoltage);
            load.Value = Value(status?.LoadPercent);
            frequency.Value = Value(status?.InputFrequency);
            batteryVoltage.Value = Value(status?.BatteryVoltage);
            temperature.Value = Value(status?.Temperature);
            flags.Value = status is null ? DBNull.Value : (int)status.Flags;
            insert.ExecuteNonQuery();

            if (sample.Change is { } change)
            {
                eventAt.Value = ms;
                eventFrom.Value = (int)change.From;
                eventTo.Value = (int)change.To;
                insertEvent.ExecuteNonQuery();
            }
        }

        using SqliteCommand rollUp = Command(RollUpSql, transaction);
        rollUp.Parameters.AddWithValue("$from", MinuteStart(first));
        rollUp.Parameters.AddWithValue("$to", MinuteStart(last) + MinuteMs);
        rollUp.ExecuteNonQuery();

        transaction.Commit();
    }

    private IReadOnlyList<T> Read<T>(string sql, DateTimeOffset from, DateTimeOffset to, Func<SqliteDataReader, T> map)
    {
        using SqliteCommand select = Command(sql);
        select.Parameters.AddWithValue("$from", from.ToUnixTimeMilliseconds());
        select.Parameters.AddWithValue("$to", to.ToUnixTimeMilliseconds());
        using SqliteDataReader reader = select.ExecuteReader();
        List<T> rows = [];
        while (reader.Read())
        {
            rows.Add(map(reader));
        }

        return rows;
    }

    private static HistorySample ReadSample(SqliteDataReader row) => new(
        Time(row.GetInt64(0)),
        (UpsState)row.GetInt32(1),
        Double(row, 2),
        Double(row, 3),
        Double(row, 4),
        row.IsDBNull(5) ? null : row.GetInt32(5),
        Double(row, 6),
        Double(row, 7),
        Double(row, 8),
        row.IsDBNull(9) ? null : (UpsStatusFlags)row.GetByte(9));

    private static MinuteSummary ReadMinute(SqliteDataReader row) => new(
        Time(row.GetInt64(0)),
        row.GetInt32(1),
        Summary(row, 2),
        Summary(row, 5),
        Summary(row, 8),
        Summary(row, 11),
        Summary(row, 14),
        Summary(row, 17));

    private static HistoryEvent ReadEvent(SqliteDataReader row) =>
        new(Time(row.GetInt64(0)), (UpsState)row.GetInt32(1), (UpsState)row.GetInt32(2));

    // Min, average and max in three columns from `first`; all null when no reading had the value.
    private static ValueSummary? Summary(SqliteDataReader row, int first) =>
        row.IsDBNull(first) ? null : new ValueSummary(row.GetDouble(first), row.GetDouble(first + 1), row.GetDouble(first + 2));

    private static double? Double(SqliteDataReader row, int ordinal) => row.IsDBNull(ordinal) ? null : row.GetDouble(ordinal);

    private static object Value(double? value) => value is { } number ? number : DBNull.Value;

    private static object Value(int? value) => value is { } number ? number : DBNull.Value;

    private static DateTimeOffset Time(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms);

    private static long MinuteStart(long ms) => ms / MinuteMs * MinuteMs;

    private SqliteCommand Command(string sql, SqliteTransaction? transaction = null)
    {
        SqliteCommand command = _connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        return command;
    }

    private void Execute(string sql, SqliteTransaction? transaction = null)
    {
        using SqliteCommand command = Command(sql, transaction);
        command.ExecuteNonQuery();
    }

    private Task RunAsync(Action work, CancellationToken cancellationToken) =>
        RunAsync(
            () =>
            {
                work();
                return true;
            },
            cancellationToken);

    private async Task<T> RunAsync<T>(Func<T> work, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return await Task.Run(work, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }
}
