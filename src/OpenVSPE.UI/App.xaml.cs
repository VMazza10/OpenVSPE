using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using OpenVSPE.Core;
using OpenVSPE.Core.Configuration;

namespace OpenVSPE.UI;

/// <summary>
/// Controla a inicialização da tela do OpenVSPE.
/// </summary>
public partial class App : System.Windows.Application
{
    private static Mutex? _mutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        bool peloVigiaAgendado = e.Args.Contains(Vigia.ArgumentoVigiaAgendado);
        _mutex = new Mutex(true, Vigia.MutexTela, out bool createdNew);

        // "--sair" (Reabrir_OpenVSPE.bat): só pede para a tela aberta fechar direito, sem abrir nada.
        if (e.Args.Contains(Vigia.ArgumentoSair))
        {
            if (createdNew)
                _mutex.ReleaseMutex();
            else
                PedirParaFecharTelaAberta();

            _mutex.Dispose();
            _mutex = null;
            System.Windows.Application.Current.Shutdown();
            return;
        }

        if (!createdNew)
        {
            // Já está aberto e pediram a tela (atalho da área de trabalho): traz a janela aberta para a frente.
            if (e.Args.Contains(Vigia.ArgumentoMostrarTela) && PedirParaMostrarTelaAberta())
            {
                System.Windows.Application.Current.Shutdown();
                return;
            }

            // Já está aberto: o vigia agendado e o vigia do motor saem sem avisar nada.
            if (!e.Args.Contains(Vigia.ArgumentoReaberturaTela) && !peloVigiaAgendado)
                AvisoWindow.Mostrar(null, TipoAviso.Info, "OpenVSPE", "O OpenVSPE já está em execução.");

            System.Windows.Application.Current.Shutdown();
            return;
        }

        // O vigia agendado (tarefa \OpenVSPE\Vigia) só reabre se o técnico deixou
        // "Abrir junto com o Windows" e "Reabrir sozinho se fechar" ligados.
        if (peloVigiaAgendado && !VigiaAgendadoPodeAbrir())
        {
            _mutex.ReleaseMutex();
            _mutex.Dispose();
            _mutex = null;
            System.Windows.Application.Current.Shutdown();
            return;
        }

        // Antes do motor abrir, para ele já subir com os canais do VSPE antigo.
        ImportarVspeAntigo(e.Args);

        // Inicia o motor na sessão do usuário para evitar bloqueios de driver USB na sessão 0.
        try
        {
            if (!Vigia.MotorAberto())
                Vigia.AbrirMotor(AppDomain.CurrentDomain.BaseDirectory);
        }
        catch { }

        // Qualquer saída, até por erro ou desligamento do Windows, tira o ícone da bandeja.
        // Sem isso o ícone fica "fantasma" e some só quando passam o mouse por cima.
        Exit += (_, _) => TirarIconeDaBandeja();
        SessionEnding += (_, _) => TirarIconeDaBandeja();
        DispatcherUnhandledException += (_, _) => TirarIconeDaBandeja();
        AppDomain.CurrentDomain.UnhandledException += (_, _) => TirarIconeDaBandeja();

        base.OnStartup(e);
    }

    private void TirarIconeDaBandeja()
    {
        try
        {
            if (Dispatcher.CheckAccess())
                (MainWindow as OpenVSPE.UI.MainWindow)?.TirarIconeDaBandeja();
            else
                Dispatcher.Invoke(() => (MainWindow as OpenVSPE.UI.MainWindow)?.TirarIconeDaBandeja(),
                    DispatcherPriority.Send, CancellationToken.None, TimeSpan.FromSeconds(2));
        }
        catch
        {
            // Saindo por erro: não troca o erro original por outro.
        }
    }

    private static void PedirParaFecharTelaAberta()
    {
        try
        {
            using var evento = EventWaitHandle.OpenExisting(Vigia.EventoFecharTela);
            evento.Set();
        }
        catch (Exception ex) when (ex is WaitHandleCannotBeOpenedException or UnauthorizedAccessException or IOException)
        {
            // Tela antiga, sem o sinal: o .bat encerra à força em seguida.
        }
    }

    // Avisa a tela já aberta para aparecer. Falha (ex.: a aberta roda como administrador) cai no aviso antigo.
    private static bool PedirParaMostrarTelaAberta()
    {
        try
        {
            using var evento = EventWaitHandle.OpenExisting(Vigia.EventoMostrarTela);
            return evento.Set();
        }
        catch (Exception ex) when (ex is WaitHandleCannotBeOpenedException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    // O instalador passa o .vspe do VSPE antigo; os canais dele entram só se não houver nenhum canal.
    private static void ImportarVspeAntigo(string[] args)
    {
        int indice = Array.IndexOf(args, Vigia.ArgumentoImportarVspe);
        if (indice < 0 || indice + 1 >= args.Length)
            return;

        try
        {
            new ConfigManager().ImportarVspeSeNaoTemCanais(args[indice + 1]);
        }
        catch
        {
            // Arquivo estranho: abre normal, o técnico cadastra os canais na mão.
        }
    }

    private static bool VigiaAgendadoPodeAbrir()
    {
        try
        {
            if (!new ConfigManager().Carregar().ReabrirSozinho)
                return false;

            var pastaInicializar = Environment.GetFolderPath(
                Environment.SpecialFolder.Startup, Environment.SpecialFolderOption.DoNotVerify);
            return string.IsNullOrEmpty(pastaInicializar)
                || File.Exists(Path.Combine(pastaInicializar, "OpenVSPE.lnk"));
        }
        catch
        {
            return true;
        }
    }
}

