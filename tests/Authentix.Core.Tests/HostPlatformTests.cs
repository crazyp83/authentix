using System.Runtime.InteropServices;
using Authentix.Core.Common;
using Authentix.Core.Platform;

namespace Authentix.Core.Tests;

public sealed class HostPlatformTests
{
    [Theory]
    [InlineData("win", Architecture.X64, "win-x64")]
    [InlineData("win", Architecture.Arm64, "win-arm64")]
    [InlineData("linux", Architecture.X64, "linux-x64")]
    [InlineData("linux", Architecture.Arm64, "linux-arm64")]
    public void Maps_os_and_architecture_to_rid(string os, Architecture architecture, string expected) =>
        Assert.Equal(expected, HostPlatform.ToRid(os, architecture));

    [Fact]
    public void Rejects_unsupported_architecture() =>
        Assert.Throws<AuthentixException>(() => HostPlatform.ToRid("win", Architecture.X86));

    [Fact]
    public void Detects_the_machine_running_the_tests() =>
        Assert.Contains(HostPlatform.Detect().Rid, HostPlatform.SupportedRids);

    [Fact]
    public void Reads_the_ubuntu_version() =>
        Assert.Equal(new Version(24, 4), HostPlatform.ParseUbuntuVersion(["NAME=\"Ubuntu\"", "ID=ubuntu", "VERSION_ID=\"24.04\""]));

    [Fact]
    public void Ignores_other_distributions() =>
        Assert.Null(HostPlatform.ParseUbuntuVersion(["ID=fedora", "VERSION_ID=43"]));
}
