using System.Net;
using OpenVSPE.Core.Configuration;
using OpenVSPE.Core.Models;
using OpenVSPE.Core.Networking;

namespace OpenVSPE.Tests;

public class IpEscutaTests
{
    private static readonly IPAddress IpDoPc = IPAddress.Parse("192.168.1.49");
    private static IEnumerable<IPAddress> IpsDoPc() => new[] { IpDoPc, IPAddress.Loopback };

    [Theory]
    [InlineData(null, "0.0.0.0")]
    [InlineData("", "0.0.0.0")]
    [InlineData("  ", "0.0.0.0")]
    [InlineData("*", "0.0.0.0")]
    [InlineData("Todas", "0.0.0.0")]
    [InlineData("localhost", "127.0.0.1")]
    [InlineData(" LOCALHOST ", "127.0.0.1")]
    [InlineData(" 192.168.1.49 ", "192.168.1.49")]
    public void Normalizar_TrataApelidos(string? entrada, string esperado)
    {
        Assert.Equal(esperado, IpEscuta.Normalizar(entrada));
    }

    [Theory]
    [InlineData("0.0.0.0", true)]
    [InlineData("localhost", true)]
    [InlineData("", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("abc", false)]
    [InlineData("300.1.1.1", false)]
    public void EhValido(string entrada, bool esperado)
    {
        Assert.Equal(esperado, IpEscuta.EhValido(entrada));
    }

    [Fact]
    public void Resolver_Localhost_UsaLoopbackSemAviso()
    {
        var ip = IpEscuta.Resolver("localhost", IpsDoPc, out var aviso);
        Assert.Equal(IPAddress.Loopback, ip);
        Assert.Null(aviso);
    }

    [Fact]
    public void Resolver_Vazio_UsaTodasInterfaces()
    {
        var ip = IpEscuta.Resolver("", IpsDoPc, out var aviso);
        Assert.Equal(IPAddress.Any, ip);
        Assert.Null(aviso);
    }

    [Fact]
    public void Resolver_IpQueExisteNoPc_MantemOIp()
    {
        var ip = IpEscuta.Resolver("192.168.1.49", IpsDoPc, out var aviso);
        Assert.Equal(IpDoPc, ip);
        Assert.Null(aviso);
    }

    [Fact]
    public void Resolver_IpQueMudou_CaiParaTodasInterfacesComAviso()
    {
        var ip = IpEscuta.Resolver("192.168.0.20", IpsDoPc, out var aviso);
        Assert.Equal(IPAddress.Any, ip);
        Assert.NotNull(aviso);
    }

    [Fact]
    public void Resolver_TextoInvalido_CaiParaTodasInterfacesComAviso()
    {
        var ip = IpEscuta.Resolver("impressora", IpsDoPc, out var aviso);
        Assert.Equal(IPAddress.Any, ip);
        Assert.NotNull(aviso);
    }

    [Fact]
    public void ValidarConflitos_LocalhostE127_SaoOMesmoEndereco()
    {
        var config = new AppConfig
        {
            Canais =
            {
                new ChannelConfig { Nome = "A", Tipo = ChannelType.Printer, IpEscuta = "localhost", PortaTcp = 9100 },
                new ChannelConfig { Nome = "B", Tipo = ChannelType.Printer, IpEscuta = "127.0.0.1", PortaTcp = 9100 },
            }
        };

        Assert.Single(ConfigManager.ValidarConflitos(config));
    }
}
