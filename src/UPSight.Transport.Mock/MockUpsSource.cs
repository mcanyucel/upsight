// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Abstractions;

namespace UPSight.Transport.Mock;

/// <summary>"Opens" a simulated UPS: the power cut from <see cref="MockScenarios.PowerCut"/> unless told otherwise.</summary>
/// <param name="scenario">Makes the simulated UPS, such as <see cref="MockScenarios.LongOutage"/>; null for the power cut.</param>
public sealed class MockUpsSource(Func<MockTransport>? scenario = null) : IUpsSource
{
    public bool IsSimulated => true;

    /// <summary>Always succeeds, with a fresh scenario each time.</summary>
    public UpsOpenResult OpenFirst() => new((scenario ?? MockScenarios.PowerCut)(), null, null);
}
