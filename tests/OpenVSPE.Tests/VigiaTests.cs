using OpenVSPE.Core;
using OpenVSPE.Core.Models;

namespace OpenVSPE.Tests;

public class VigiaTests : IDisposable
{
    private readonly DirectoryInfo _pasta = Directory.CreateTempSubdirectory("openvspe_vigia-");

    public void Dispose()
    {
        foreach (var arquivo in _pasta.EnumerateFiles())
            arquivo.Delete();
        _pasta.Delete();
    }

    [Fact]
    public void AcharExeTela_PrefereVersionado()
    {
        CriarArquivo("OpenVSPE.UI.exe");
        CriarArquivo("OpenVSPE_Zzz.exe");
        var exec = CriarArquivo("OpenVSPE_V2.0.8.exe");

        Assert.Equal(exec, Vigia.AcharExeTela(_pasta.FullName));
    }

    [Fact]
    public void AcharExeTela_PegaMaisNovo()
    {
        CriarArquivo("OpenVSPE_V2.0.7.exe");
        var exec = CriarArquivo("OpenVSPE_V2.0.8.exe");

        Assert.Equal(exec, Vigia.AcharExeTela(_pasta.FullName));
    }

    [Fact]
    public void AcharExeTela_SemVersionado_PegaPrimeiroEmOrdemDecrescente()
    {
        CriarArquivo("OpenVSPE_A.exe");
        var exec = CriarArquivo("OpenVSPE_B.exe");

        Assert.Equal(exec, Vigia.AcharExeTela(_pasta.FullName));
    }

    [Fact]
    public void AcharExeTela_SemExe_Null()
    {
        Assert.Null(Vigia.AcharExeTela(_pasta.FullName));
        CriarArquivo("reparar_balanca.bat");

        Assert.Null(Vigia.AcharExeTela(_pasta.FullName));
        Assert.Null(Vigia.AcharExeTela(Path.Combine(_pasta.FullName, "inexistente")));
    }

    [Fact]
    public void EsperarVagaMotor_MutexAbandonado_ContaComoLivre()
    {
        using var mutex = new Mutex(false, null);
        // Simula o motor antigo encerrado à força: a thread pega o mutex e termina sem soltar.
        var antigo = new Thread(() => mutex.WaitOne());
        antigo.Start();
        antigo.Join();

        Assert.True(Vigia.EsperarVagaMotor(mutex, TimeSpan.FromSeconds(2)));
        mutex.ReleaseMutex();
    }

    [Fact]
    public void EsperarVagaMotor_AntigoSoltaDentroDoPrazo_True()
    {
        using var mutex = new Mutex(false, null);
        using var pegou = new ManualResetEventSlim();
        var antigo = new Thread(() =>
        {
            mutex.WaitOne();
            pegou.Set();
            Thread.Sleep(300);
            mutex.ReleaseMutex();
        });
        antigo.Start();
        pegou.Wait();

        Assert.True(Vigia.EsperarVagaMotor(mutex, TimeSpan.FromSeconds(5)));
        mutex.ReleaseMutex();
        antigo.Join();
    }

    [Fact]
    public void EsperarVagaMotor_AntigoNaoSolta_False()
    {
        using var mutex = new Mutex(false, null);
        using var pegou = new ManualResetEventSlim();
        using var soltar = new ManualResetEventSlim();
        var antigo = new Thread(() =>
        {
            mutex.WaitOne();
            pegou.Set();
            soltar.Wait();
            mutex.ReleaseMutex();
        });
        antigo.Start();
        pegou.Wait();

        Assert.False(Vigia.EsperarVagaMotor(mutex, TimeSpan.FromMilliseconds(200)));
        soltar.Set();
        antigo.Join();
    }

    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(true, false, true, false)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, false, false)]
    public void TarefaPodeAbrir_RespeitaAsOpcoes(bool abrir, bool reabrir, bool noLogon, bool noVigia)
    {
        var config = new AppConfig { AbrirComWindows = abrir, ReabrirSozinho = reabrir };

        Assert.Equal(noLogon, Vigia.TarefaPodeAbrir(config, noLogon: true));
        Assert.Equal(noVigia, Vigia.TarefaPodeAbrir(config, noLogon: false));
    }

    [Theory]
    [InlineData(new int[0], false)]
    [InlineData(new[] { 2 }, false)]    // o motor deste usuário
    [InlineData(new[] { 0 }, false)]    // sessão dos serviços
    [InlineData(new[] { 1 }, true)]     // outro usuário logado
    [InlineData(new[] { 0, 2, 3 }, true)]
    public void TemOutraSessao_SoContaOutroUsuario(int[] sessoes, bool esperado)
    {
        Assert.Equal(esperado, Vigia.TemOutraSessao(sessoes, sessaoAtual: 2));
    }

    private string CriarArquivo(string nome)
    {
        var caminho = Path.Combine(_pasta.FullName, nome);
        File.WriteAllText(caminho, "");
        return caminho;
    }
}
