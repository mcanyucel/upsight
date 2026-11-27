// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Abstractions;
using UPSight.Core.Protocol;

namespace UPSight.Core.Tests.Protocol;

public sealed class StringDescriptorIndexTests
{
    [Theory]
    [InlineData(UpsQuery.Status, 3)]
    [InlineData(UpsQuery.Info, 12)]
    [InlineData(UpsQuery.Rating, 13)]
    public void Maps_each_query_to_its_verified_index(UpsQuery query, byte expected)
    {
        Assert.Equal(expected, StringDescriptorIndex.For(query));
    }

    // Safety net: fails if anyone maps a query to a new index. That must be a deliberate change
    // to this test, docs/PROTOCOL.md and docs/SAFETY.md, never a side effect.
    [Fact]
    public void Only_ever_uses_the_verified_indices()
    {
        byte[] used = [.. Enum.GetValues<UpsQuery>().Select(StringDescriptorIndex.For).Order()];

        Assert.Equal([3, 12, 13], used);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(255)]
    public void Rejects_values_that_are_not_a_defined_query(int value)
    {
        // Any int can be cast to an enum type, so (UpsQuery)4 compiles. It must not reach the UPS.
        Assert.Throws<ArgumentOutOfRangeException>(() => StringDescriptorIndex.For((UpsQuery)value));
    }
}
