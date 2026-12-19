using OpenVSPE.Core.Impressora;

namespace OpenVSPE.Tests;

public class EventosImpressoraTests
{
    private static readonly DateTime Agora = new(2026, 12, 19, 10, 0, 0);

    [Fact]
    public void Historico_GuardaSoOsUltimos()
    {
        var h = new HistoricoEventosImpressora { Maximo = 3 };
        for (int i = 1; i <= 5; i++) h.Registrar($"e{i}", Agora);

        var lista = h.Listar();
        Assert.Equal(new[] { "e3", "e4", "e5" }, lista.Select(e => e.Texto));
        Assert.Equal(5, lista.Last().Seq);
    }

    [Fact]
    public void Leitor_MostraSoOsNovos()
    {
        var h = new HistoricoEventosImpressora();
        var leitor = new LeitorEventosImpressora();
        h.Registrar("Tentando destravar", Agora);

        Assert.Single(leitor.Novos("c", h.Listar(), Agora));
        Assert.Empty(leitor.Novos("c", h.Listar(), Agora));

        h.Registrar("Mandei imprimir de novo", Agora);
        h.Registrar("Impressão destravada", Agora);
        Assert.Equal(new[] { "Mandei imprimir de novo", "Impressão destravada" },
            leitor.Novos("c", h.Listar(), Agora).Select(e => e.Texto));
    }

    [Fact]
    public void Leitor_PrimeiraLeitura_NaoRepeteHistoricoAntigo()
    {
        var h = new HistoricoEventosImpressora();
        h.Registrar("antigo", Agora.AddMinutes(-10));
        h.Registrar("recente", Agora.AddSeconds(-20));

        var novos = new LeitorEventosImpressora().Novos("c", h.Listar(), Agora);
        Assert.Equal(new[] { "recente" }, novos.Select(e => e.Texto));
    }

    [Fact]
    public void Leitor_MotorReiniciado_MostraDeNovo()
    {
        var leitor = new LeitorEventosImpressora();
        var antes = new HistoricoEventosImpressora();
        for (int i = 0; i < 5; i++) antes.Registrar("x", Agora);
        leitor.Novos("c", antes.Listar(), Agora);

        var depois = new HistoricoEventosImpressora();
        depois.Registrar("novo motor", Agora);
        Assert.Equal(new[] { "novo motor" }, leitor.Novos("c", depois.Listar(), Agora).Select(e => e.Texto));
    }

    [Fact]
    public void Leitor_SemEventos_NaoQuebra() =>
        Assert.Empty(new LeitorEventosImpressora().Novos("c", null, Agora));
}
