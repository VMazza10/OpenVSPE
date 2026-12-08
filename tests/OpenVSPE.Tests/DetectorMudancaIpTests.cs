using OpenVSPE.Core.Configuration;
using OpenVSPE.Core.Networking;

namespace OpenVSPE.Tests;

public class DetectorMudancaIpTests
{
    private static readonly DateTime T0 = new(2026, 12, 8, 10, 0, 0);

    private static DetectorMudancaIp Novo(string? ip) => new(ip, TimeSpan.FromSeconds(15));

    [Fact]
    public void SemIpConhecido_RegistraOPrincipal()
    {
        var d = Novo(null);

        var estado = d.Verificar(new[] { "10.0.0.5", "192.168.0.10" }, "192.168.0.10", T0);

        Assert.Equal(EstadoIpLocal.Registrado, estado);
        Assert.Equal("192.168.0.10", d.IpConhecido);
    }

    [Fact]
    public void IpConhecidoAindaNoComputador_EhIgual_MesmoComOutraPlacaPrincipal()
    {
        // Ex.: uma VPN virou a rota padrão, mas o IP da rede local continua lá.
        var d = Novo("192.168.0.10");

        var estado = d.Verificar(new[] { "192.168.0.10", "10.8.0.2" }, "10.8.0.2", T0);

        Assert.Equal(EstadoIpLocal.Igual, estado);
    }

    [Fact]
    public void IpSumiu_SoAcusaDepoisDoTempoDeConfirmacao()
    {
        var d = Novo("192.168.0.10");
        var ips = new[] { "192.168.0.25" };

        Assert.Equal(EstadoIpLocal.Suspeito, d.Verificar(ips, "192.168.0.25", T0));
        Assert.Equal(EstadoIpLocal.Suspeito, d.Verificar(ips, "192.168.0.25", T0.AddSeconds(14)));
        Assert.Equal(EstadoIpLocal.Mudou, d.Verificar(ips, "192.168.0.25", T0.AddSeconds(15)));
        Assert.Equal("192.168.0.25", d.IpNovo);
        Assert.Equal("192.168.0.10", d.IpConhecido);

        // Continua acusando enquanto ninguém aceitar o IP novo.
        Assert.Equal(EstadoIpLocal.Mudou, d.Verificar(ips, "192.168.0.25", T0.AddMinutes(5)));
    }

    [Fact]
    public void IpVoltaAntesDaConfirmacao_NaoAcusa()
    {
        var d = Novo("192.168.0.10");

        d.Verificar(new[] { "192.168.0.25" }, null, T0);
        Assert.Equal(EstadoIpLocal.Igual, d.Verificar(new[] { "192.168.0.10" }, null, T0.AddSeconds(5)));
        Assert.Equal(EstadoIpLocal.Suspeito, d.Verificar(new[] { "192.168.0.25" }, null, T0.AddSeconds(20)));
    }

    [Fact]
    public void SemRede_NaoAcusaMudanca()
    {
        var d = Novo("192.168.0.10");

        Assert.Equal(EstadoIpLocal.SemRede, d.Verificar(Array.Empty<string>(), null, T0));
        Assert.Equal(EstadoIpLocal.SemRede, d.Verificar(Array.Empty<string>(), null, T0.AddMinutes(10)));
        Assert.Equal("192.168.0.10", d.IpConhecido);
    }

    [Fact]
    public void Aceitar_TrocaOIpConhecido()
    {
        var d = Novo("192.168.0.10");
        var ips = new[] { "192.168.0.25" };
        d.Verificar(ips, null, T0);
        d.Verificar(ips, null, T0.AddSeconds(30));

        d.Aceitar("192.168.0.25");

        Assert.Equal("192.168.0.25", d.IpConhecido);
        Assert.Null(d.IpNovo);
        Assert.Equal(EstadoIpLocal.Igual, d.Verificar(ips, null, T0.AddSeconds(35)));
    }

    [Fact]
    public void ConfigAntiga_AlertaLigadoESemIpConhecido()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "openvspe-tests-" + Guid.NewGuid());
        try
        {
            var mgr = new ConfigManager(pasta);
            File.WriteAllText(mgr.ConfigPath, "{\"canais\":[]}");

            var config = mgr.Carregar();

            Assert.True(config.AlertarMudancaIp);
            Assert.Null(config.IpConhecido);
        }
        finally
        {
            if (Directory.Exists(pasta)) Directory.Delete(pasta, true);
        }
    }
}
