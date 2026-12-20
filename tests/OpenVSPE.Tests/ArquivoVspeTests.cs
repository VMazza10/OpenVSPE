using System.Text;
using OpenVSPE.Core.Configuration;
using OpenVSPE.Core.Models;

namespace OpenVSPE.Tests;

public class ArquivoVspeTests
{
    // Monta um .vspe do jeito que o VSPE grava: quantidade, depois tipo e parâmetros com o tamanho na frente.
    private static byte[] Vspe(params (string Tipo, string Parametros)[] dispositivos)
    {
        using var memoria = new MemoryStream();
        using var escritor = new BinaryWriter(memoria);
        escritor.Write(dispositivos.Length);
        foreach (var (tipo, parametros) in dispositivos)
        {
            foreach (var texto in new[] { tipo, parametros })
            {
                var bytes = Encoding.ASCII.GetBytes(texto);
                escritor.Write(bytes.Length);
                escritor.Write(bytes);
            }
        }
        return memoria.ToArray();
    }

    // teste.vspe enviado pelo usuário (51 bytes), byte a byte.
    private static readonly byte[] ArquivoReal = Convert.FromHexString(
        "01000000090000005463705365727665721e000000353535353b333b31393230302c302c382c312c302c2d313b313b3b303b30");

    [Fact]
    public void ArquivoReal_ViraCanalSerial()
    {
        var canal = Assert.Single(ArquivoVspe.LerCanais(ArquivoReal));

        Assert.Equal(ChannelType.Serial, canal.Tipo);
        Assert.Equal("COM3", canal.Nome);
        Assert.Equal("COM3", canal.PortaCom);
        Assert.Equal(5555, canal.PortaTcp);
        Assert.Equal(19200, canal.BaudRate);
        Assert.Equal(Parity.None, canal.Paridade);
        Assert.Equal(8, canal.DataBits);
        Assert.Equal(StopBits.One, canal.StopBits);
        Assert.Equal(Handshake.None, canal.ControleFluxo);
        Assert.Equal("0.0.0.0", canal.IpEscuta);
        Assert.True(canal.Habilitado);
        Assert.False(canal.IsBalanca);
    }

    [Fact]
    public void MesmoArquivo_MesmoId()
    {
        Assert.Equal(ArquivoVspe.LerCanais(ArquivoReal)[0].Id, ArquivoVspe.LerCanais(ArquivoReal)[0].Id);
    }

    [Fact]
    public void VariosCanais_ParidadeEParada()
    {
        var canais = ArquivoVspe.LerCanais(Vspe(
            ("TcpServer", "4001;1;9600,2,7,2,0,-1;1;;0;0"),
            ("TcpServer", "8899;12;4800,1,8,1,0,-1;1;;0;0")));

        Assert.Collection(canais,
            canal =>
            {
                Assert.Equal("COM1", canal.PortaCom);
                Assert.Equal(4001, canal.PortaTcp);
                Assert.Equal(9600, canal.BaudRate);
                Assert.Equal(Parity.Even, canal.Paridade);
                Assert.Equal(7, canal.DataBits);
                Assert.Equal(StopBits.Two, canal.StopBits);
            },
            canal =>
            {
                Assert.Equal("COM12", canal.PortaCom);
                Assert.Equal(Parity.Odd, canal.Paridade);
                // 8899 é a porta de balança do NetPrint.
                Assert.True(canal.IsBalanca);
            });
    }

    [Fact]
    public void OutroTipoDeDispositivo_FicaDeFora()
    {
        var (canais, ignorados) = ArquivoVspe.Ler(Vspe(
            ("Connector", "5;0"),
            ("TcpServer", "5555;3;19200,0,8,1,0,-1;1;;0;0")));

        Assert.Single(canais);
        Assert.Equal(1, ignorados);
    }

    [Theory]
    [InlineData("")]
    [InlineData("01000000")]
    [InlineData("0100000009000000546370")]
    [InlineData("ffffffff")]
    public void ArquivoQuebrado_Recusa(string hex)
    {
        Assert.Throws<InvalidDataException>(() => ArquivoVspe.LerCanais(Convert.FromHexString(hex)));
    }

    [Theory]
    [InlineData("abc;3;19200,0,8,1,0,-1")]
    [InlineData("5555;x;19200,0,8,1,0,-1")]
    [InlineData("5555")]
    [InlineData("70000;3;19200,0,8,1,0,-1")]
    public void CanalQuebrado_Recusa(string parametros)
    {
        Assert.Throws<InvalidDataException>(() => ArquivoVspe.LerCanais(Vspe(("TcpServer", parametros))));
    }

    [Fact]
    public void SemCanalDeRede_Recusa()
    {
        Assert.Throws<InvalidDataException>(() => ConfigManager.LerCanaisVspe(Vspe(("Connector", "5;0"))));
    }

    [Fact]
    public void PortaRepetida_Recusa()
    {
        Assert.Throws<InvalidDataException>(() => ConfigManager.LerCanaisVspe(Vspe(
            ("TcpServer", "5555;3;19200,0,8,1,0,-1"),
            ("TcpServer", "5555;4;19200,0,8,1,0,-1"))));
    }

    [Fact]
    public void LerCanaisDoArquivo_EscolhePelaExtensao()
    {
        var pasta = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var vspe = Path.Combine(pasta, "cliente.VSPE");
            File.WriteAllBytes(vspe, ArquivoReal);
            Assert.Equal("COM3", Assert.Single(ConfigManager.LerCanaisDoArquivo(vspe)).PortaCom);

            var json = Path.Combine(pasta, "canais.json");
            File.WriteAllText(json, ConfigManager.ExportarCanais(new AppConfig { Canais = [new ChannelConfig { Nome = "Impressora", Tipo = ChannelType.Printer, PortaTcp = 9100 }] }));
            Assert.Equal("Impressora", Assert.Single(ConfigManager.LerCanaisDoArquivo(json)).Nome);
        }
        finally
        {
            Directory.Delete(pasta, true);
        }
    }

    [Fact]
    public void Instalacao_TrazCanaisSoSeNaoTemNenhum()
    {
        var pasta = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var vspe = Path.Combine(pasta, "vspe-antigo.vspe");
            File.WriteAllBytes(vspe, ArquivoReal);
            var manager = new ConfigManager(pasta);

            Assert.Equal(1, manager.ImportarVspeSeNaoTemCanais(vspe));
            Assert.Equal("COM3", Assert.Single(manager.Carregar().Canais).PortaCom);

            // Já tem canal: não troca nada, nem se o arquivo mudar.
            File.WriteAllBytes(vspe, Vspe(("TcpServer", "4001;1;9600,0,8,1,0,-1"), ("TcpServer", "4002;2;9600,0,8,1,0,-1")));
            Assert.Equal(0, manager.ImportarVspeSeNaoTemCanais(vspe));
            Assert.Equal("COM3", Assert.Single(manager.Carregar().Canais).PortaCom);
        }
        finally
        {
            Directory.Delete(pasta, true);
        }
    }

    [Fact]
    public void Instalacao_SemArquivo_NaoFazNada()
    {
        var pasta = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var manager = new ConfigManager(pasta);
            Assert.Equal(0, manager.ImportarVspeSeNaoTemCanais(Path.Combine(pasta, "nao-existe.vspe")));
            Assert.Empty(manager.Carregar().Canais);
        }
        finally
        {
            Directory.Delete(pasta, true);
        }
    }
}
