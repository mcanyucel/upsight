// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.App.Tests;

// Synchronous on purpose: a mutex belongs to the thread that took it.
public sealed class SingleInstanceTests
{
    private static string UniqueName() => $"UPSight.Tests.{Guid.NewGuid():N}";

    [Fact]
    public void The_first_copy_runs_and_a_second_does_not()
    {
        string name = UniqueName();

        using SingleInstance first = SingleInstance.Acquire(name);
        using SingleInstance second = SingleInstance.Acquire(name);

        Assert.True(first.IsFirst);
        Assert.False(second.IsFirst);
    }

    [Fact]
    public void A_new_copy_is_first_again_after_the_first_one_ends()
    {
        string name = UniqueName();
        SingleInstance.Acquire(name).Dispose();

        using SingleInstance again = SingleInstance.Acquire(name);

        Assert.True(again.IsFirst);
    }

    [Fact]
    public void A_second_copy_asks_the_first_to_show_its_window()
    {
        string name = UniqueName();
        using var shown = new ManualResetEventSlim();
        using SingleInstance first = SingleInstance.Acquire(name);
        first.ListenForShow(shown.Set);

        using (SingleInstance second = SingleInstance.Acquire(name))
        {
            second.ShowFirst();
        }

        Assert.True(shown.Wait(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Release_lets_go_of_the_mutex_and_Hold_takes_it_again()
    {
        string name = UniqueName();
        using SingleInstance app = SingleInstance.Acquire(name);

        app.Release();
        Assert.False(Mutex.TryOpenExisting($"Local\\{name}", out _));

        app.Hold();
        Assert.True(Mutex.TryOpenExisting($"Local\\{name}", out Mutex? held));
        held.Dispose();
    }

    [Fact]
    public void Different_names_do_not_block_each_other()
    {
        using SingleInstance real = SingleInstance.Acquire(UniqueName());
        using SingleInstance mock = SingleInstance.Acquire(UniqueName());

        Assert.True(real.IsFirst);
        Assert.True(mock.IsFirst);
    }
}
