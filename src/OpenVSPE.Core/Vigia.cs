using System.ComponentModel;
using System.Diagnostics;
using OpenVSPE.Core.Models;

namespace OpenVSPE.Core
{
    /// <summary>
    /// Verifica e religa a tela e o motor do OpenVSPE.
    /// </summary>
    public static class Vigia
    {
        public const string MutexTela = "OpenVSPE_SingleInstance_Mutex";
        public const string MutexMotor = "OpenVSPE_Motor_Mutex";
        public const string ProcessoMotor = "OpenVSPE.Service";
        public const string ArgumentoReaberturaTela = "--reaberta-pelo-vigia";

        /// <summary>Argumento usado pela tarefa agendada \OpenVSPE\Vigia (criada pelo instalador).</summary>
        public const string ArgumentoVigiaAgendado = "--vigia-agendado";

        /// <summary>Argumento usado pela tarefa agendada \OpenVSPE\Iniciar, que abre o OpenVSPE no logon.</summary>
        public const string ArgumentoInicioWindows = "--inicio-windows";

        /// <summary>
        /// Abre a tela visível em vez de só na bandeja. Usado pelo instalador ao terminar
        /// e pelo atalho da área de trabalho; o início junto com o Windows não usa.
        /// </summary>
        public const string ArgumentoMostrarTela = "--mostrar";

        /// <summary>
        /// Usado pelo botão "Reiniciar motor": o motor novo espera o antigo fechar
        /// (até <see cref="EsperaReinicioMotorSegundos"/> s) em vez de sair na hora.
        /// </summary>
        public const string ArgumentoReinicioMotor = "--reinicio";

        public const int EsperaReinicioMotorSegundos = 30;

        /// <summary>Sinal para a tela já aberta aparecer (quando alguém abre o atalho de novo).</summary>
        public const string EventoMostrarTela = "OpenVSPE_MostrarTela_Evento";

        /// <summary>
        /// Sinal para a tela fechar direito (tirando o ícone da bandeja). Usado pelo instalador e
        /// pelo Reabrir_OpenVSPE.bat antes de encerrar à força: processo morto deixa ícone fantasma.
        /// O instalador repete este nome porque não referencia o Core.
        /// </summary>
        public const string EventoFecharTela = "OpenVSPE_FecharTela_Evento";

        /// <summary>Abre uma cópia só para pedir à tela aberta que feche (ver <see cref="EventoFecharTela"/>).</summary>
        public const string ArgumentoSair = "--sair";

        /// <summary>
        /// "--importar-vspe &lt;arquivo&gt;": o instalador achou o VSPE antigo e passa o .vspe dele.
        /// A tela traz os canais se o OpenVSPE ainda não tiver nenhum. O instalador repete este nome.
        /// </summary>
        public const string ArgumentoImportarVspe = "--importar-vspe";

        public static string? AcharExeTela(string pastaUi)
        {
            try
            {
                return Directory.EnumerateFiles(pastaUi, "OpenVSPE*.exe")
                    .OrderByDescending(arquivo => Path.GetFileName(arquivo).Contains("_v", StringComparison.OrdinalIgnoreCase))
                    .ThenByDescending(arquivo => arquivo)
                    .FirstOrDefault();
            }
            catch (DirectoryNotFoundException)
            {
                return null;
            }
        }

        /// <summary>
        /// Pega a vaga (mutex) da tela ou do motor. Nulo quando ela é de um programa aberto com outra conta
        /// nesta mesma sessão (ex.: pelo instalador, com a senha do administrador): conta como já aberto.
        /// </summary>
        public static Mutex? PegarVaga(string nome, out bool nova)
        {
            try
            {
                return new Mutex(true, nome, out nova);
            }
            catch (UnauthorizedAccessException)
            {
                nova = false;
                return null;
            }
        }

        public static bool TelaAberta()
        {
            try
            {
                bool existe = Mutex.TryOpenExisting(MutexTela, out var mutex);
                mutex?.Dispose();
                return existe;
            }
            catch (UnauthorizedAccessException)
            {
                return true; // Aberta com outra conta nesta sessão.
            }
        }

        /// <summary>
        /// Diz se uma tarefa agendada pode abrir o OpenVSPE, conforme as opções do técnico.
        /// No logon vale "Abrir junto com o Windows"; o vigia de cada minuto precisa também de "Reabrir sozinho se fechar".
        /// </summary>
        public static bool TarefaPodeAbrir(AppConfig config, bool noLogon) =>
            config.AbrirComWindows && (noLogon || config.ReabrirSozinho);

        /// <summary>
        /// O motor já roda em outro usuário do Windows ("Trocar usuário")? Os dois disputariam
        /// a mesma porta TCP e a mesma COM, então só o primeiro fica aberto.
        /// </summary>
        public static bool MotorEmOutroUsuario()
        {
            using var atual = Process.GetCurrentProcess();
            var sessoes = new List<int>();
            foreach (var motor in Process.GetProcessesByName(ProcessoMotor))
            {
                using (motor)
                {
                    try
                    {
                        sessoes.Add(motor.SessionId);
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
                    {
                        // Fechou enquanto era consultado.
                    }
                }
            }

            return TemOutraSessao(sessoes, atual.SessionId);
        }

        /// <summary>A sessão 0 é a dos serviços, não a de um usuário.</summary>
        public static bool TemOutraSessao(IEnumerable<int> sessoes, int sessaoAtual) =>
            sessoes.Any(sessao => sessao != 0 && sessao != sessaoAtual);

        public static bool MotorAberto()
        {
            var motores = Process.GetProcessesByName(ProcessoMotor);
            foreach (var motor in motores)
                motor.Dispose();

            return motores.Length > 0;
        }

        public static bool AbrirMotor(string pastaUi, bool reinicio = false)
        {
            var exe = Path.Combine(pastaUi, "..", "service", ProcessoMotor + ".exe");
            if (!File.Exists(exe))
                return false;

            var info = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            if (reinicio)
                info.ArgumentList.Add(ArgumentoReinicioMotor);

            return Iniciar(info);
        }

        /// <summary>
        /// Espera a vaga do motor (mutex) ficar livre. Um motor antigo encerrado à força
        /// deixa o mutex abandonado: isso também conta como livre.
        /// </summary>
        public static bool EsperarVagaMotor(Mutex mutex, TimeSpan prazo)
        {
            try
            {
                return mutex.WaitOne(prazo);
            }
            catch (AbandonedMutexException)
            {
                return true;
            }
        }

        public static bool AbrirTela(string pastaMotor)
        {
            var pastaUi = Path.Combine(pastaMotor, "..", "ui");
            string? exe;
            try
            {
                exe = AcharExeTela(pastaUi);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return false;
            }

            if (exe is null)
                return false;

            return Iniciar(new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                WorkingDirectory = pastaUi,
                ArgumentList = { ArgumentoReaberturaTela }
            });
        }

        private static bool Iniciar(ProcessStartInfo info)
        {
            try
            {
                using var processo = Process.Start(info);
                return processo is not null;
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                return false;
            }
        }
    }
}
