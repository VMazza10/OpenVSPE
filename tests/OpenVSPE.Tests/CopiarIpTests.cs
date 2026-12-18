using OpenVSPE.Core.Networking;

namespace OpenVSPE.Tests;

public class CopiarIpTests
{
    [Theory]
    [InlineData("192.168.3.100")]
    [InlineData("10.0.0.5")]
    [InlineData(" 172.16.1.20 ")]
    public void IpDeVerdadePodeSerCopiado(string ip) => Assert.True(IpLocal.PodeCopiar(ip));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("-")]
    [InlineData("0.0.0.0")]
    [InlineData("192.168.3")]
    [InlineData("abc")]
    [InlineData("::1")]
    public void TextoQueNaoEIpNaoECopiado(string? ip) => Assert.False(IpLocal.PodeCopiar(ip));
}
