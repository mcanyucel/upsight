// SPDX-License-Identifier: GPL-3.0-or-later

using UPSight.Core.Abstractions;

namespace UPSight.Transport.Mock;

/// <summary>"Opens" the simulated power cut from <see cref="MockScenarios.PowerCut"/>.</summary>
public sealed class MockUpsSource : IUpsSource
{
    public bool IsSimulated => true;

    /// <summary>Always succeeds, with a fresh scenario each time.</summary>
    public UpsOpenResult OpenFirst() => new(MockScenarios.PowerCut(), null, null);
}
