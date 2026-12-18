using System.Net;
using System.Net.Sockets;
using System.Text;
using OpenVSPE.Core;

namespace OpenVSPE.Tests;

public class TesteBalancaTests
{
    [Fact]
    public async Task LerAsync_PedePesoComEnqETrazLeituraLimpa()
    {
        using var motor = new TcpListener(IPAddress.Loopback, 0);
        motor.Start();
        int porta = ((IPEndPoint)motor.LocalEndpoint).Port;

        var balanca = Task.Run(async () =>
        {
            using var cliente = await motor.AcceptTcpClientAsync();
            var stream = cliente.GetStream();
            var pedido = new byte[1];
            await stream.ReadExactlyAsync(pedido);
            Assert.Equal(0x05, pedido[0]);
            await stream.WriteAsync(Encoding.ASCII.GetBytes("\x02" + "00150" + "\x03"));
            await Task.Delay(1000);
        });

        var leitura = await TesteBalanca.LerAsync("0.0.0.0", porta);

        Assert.Equal(new[] { "00150" }, leitura);
        await balanca;
    }

    [Fact]
    public async Task LerAsync_BalancaCalada_DevolveVazio()
    {
        using var motor = new TcpListener(IPAddress.Loopback, 0);
        motor.Start();
        int porta = ((IPEndPoint)motor.LocalEndpoint).Port;
        var aceitar = motor.AcceptTcpClientAsync();

        var leitura = await TesteBalanca.LerAsync("127.0.0.1", porta, esperaMs: 300);

        Assert.Empty(leitura);
        (await aceitar).Dispose();
    }

    [Theory]
    [InlineData("NNNNN", "Balança sem peso.")]
    [InlineData("NNNN", "Balança sem peso.")]
    [InlineData("IIIII", "Peso instável.")]
    [InlineData("SSSSS", "Peso acima do limite da balança.")]
    public void Interpretar_CodigoDaBalanca_DevolveMensagem(string codigo, string esperado)
    {
        var r = TesteBalanca.Interpretar(new[] { codigo });
        Assert.NotNull(r);
        Assert.Equal(esperado, r.Value.Mensagem);
    }

    [Theory]
    [InlineData("00150")]
    [InlineData("01.250")]
    public void Interpretar_PesoNormal_DevolveNull(string peso)
    {
        Assert.Null(TesteBalanca.Interpretar(new[] { peso }));
    }
}
