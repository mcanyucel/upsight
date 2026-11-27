// SPDX-License-Identifier: GPL-3.0-or-later

namespace UPSight.Core.Abstractions;

/// <summary>A UPS found on this computer, before or after it is opened.</summary>
/// <param name="Path">OS-specific device path, used to open the device.</param>
/// <param name="VendorId">USB vendor ID (0x0001 for the generic chip).</param>
/// <param name="ProductId">USB product ID (0x0000 for the generic chip).</param>
/// <param name="Product">USB product string, for example <c>MEC0003</c>, if the device has one.</param>
public sealed record UpsDeviceInfo(string Path, ushort VendorId, ushort ProductId, string? Product);
