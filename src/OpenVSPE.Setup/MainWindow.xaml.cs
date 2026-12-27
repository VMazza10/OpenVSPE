using System.Diagnostics;
using System.IO;
using System.ServiceProcess;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace OpenVSPE.Setup
{
    public partial class MainWindow : Window
    {
        private string _targetDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "OpenVSPE");

        public MainWindow()
        {
            InitializeComponent();
            MostrarVersao();
            if (Directory.Exists(_targetDir))
            {
                lblStatus.Text = "O OpenVSPE já está instalado neste computador.";
                lblDica.Text = "Você pode atualizar para esta versão (os canais configurados são mantidos) ou desinstalar.";
                txtIcone.Text = "\uE895"; // setas de atualizar
                btnInstall.Content = "Atualizar";
                btnUninstall.Visibility = Visibility.Visible;
            }
        }

        // O instalador se chama OpenVSPE_V2.0.16.exe: mostra essa versão no cabeçalho.
        private void MostrarVersao()
        {
            var nome = Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "");
            var achou = Regex.Match(nome, @"[vV](\d+\.\d+\.\d+)");
            if (!achou.Success) return;
            lblVersao.Text = "Versão " + achou.Groups[1].Value;
            bordaVersao.Visibility = Visibility.Visible;
        }

        // Modo silencioso: sem janela, sem perguntas (o VSPE antigo não é mexido).
        // A atualização automática saiu na 2.0.34, mas o modo fica: é por ele que um PC na 2.0.33
        // recebe esta versão (a última automática), que apaga a tarefa \OpenVSPE\Atualizar.
        // Roda como SYSTEM, então não abre a tela aqui (o script da 2.0.33 abre na sessão do usuário).
        private bool _silencioso;
        private string? _logSilencioso;
        private bool _abreComWindows;

        public int InstalarSilencioso(string? arquivoLog)
        {
            _silencioso = true;
            _logSilencioso = arquivoLog;
            try
            {
                PerformInstallation(removerVspAntigo: false);
                return 0;
            }
            catch (Exception ex)
            {
                Registrar("ERRO: " + ex.Message);
                return 1;
            }
        }

        private void Registrar(string texto)
        {
            if (string.IsNullOrEmpty(_logSilencioso)) return;
            try { File.AppendAllText(_logSilencioso, $"[{DateTime.Now:HH:mm:ss}] {texto}{Environment.NewLine}"); } catch { }
        }

        private void MostrarProgresso()
        {
            btnInstall.IsEnabled = btnCancel.IsEnabled = btnUninstall.IsEnabled = false;
            painelProgresso.Visibility = Visibility.Visible;
            lblDica.Visibility = Visibility.Collapsed;
            txtIcone.Text = "\uE896"; // download
        }

        private void MostrarErro()
        {
            btnInstall.IsEnabled = btnCancel.IsEnabled = btnUninstall.IsEnabled = true;
            txtIcone.Text = "\uE783"; // erro
            txtIcone.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x70, 0x70));
            bordaIcone.Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0x70, 0x70));
        }

        // Ao terminar, só o "Concluir" faz sentido na tela.
        private void MostrarSoConcluir()
        {
            txtIcone.Text = "\uE73E"; // check
            txtIcone.Foreground = new SolidColorBrush(Color.FromRgb(0x4C, 0xD9, 0x7B));
            bordaIcone.Background = new SolidColorBrush(Color.FromArgb(0x22, 0x4C, 0xD9, 0x7B));

            btnCancel.Visibility = btnUninstall.Visibility = Visibility.Collapsed;
            btnInstall.Content = "Concluir";
            btnInstall.IsEnabled = true;
            btnInstall.Click -= btnInstall_Click;
            btnInstall.Click += (s, ev) => Close();
        }

        private async void btnUninstall_Click(object sender, RoutedEventArgs e)
        {
            if (!PerguntaWindow.Perguntar(this, "Desinstalar", "Remover o OpenVSPE deste computador?",
                    Array.Empty<string>(), "", textoSim: "Sim, remover"))
                return;

            bool apagarCanais = PerguntaWindow.Perguntar(this, "Desinstalar", "Apagar também os canais e os logs?",
                Array.Empty<string>(), "Escolha Não se for instalar de novo.", padraoNao: true);

            try
            {
                lblStatus.Text = "Removendo o OpenVSPE...";
                MostrarProgresso();

                await Task.Run(() => PerformUninstall(apagarCanais));

                lblStatus.Text = "OpenVSPE removido deste computador.";
                lblSubStatus.Text = apagarCanais ? "Os canais e os logs também foram apagados." : "Os canais ficaram guardados para uma próxima instalação.";
                MostrarSoConcluir();
            }
            catch (Exception ex)
            {
                lblStatus.Text = "Não foi possível desinstalar.";
                MostrarErro();
                PerguntaWindow.Avisar(this, "Desinstalar", "Não foi possível desinstalar.", "", ex.Message);
            }
        }

        private void PerformUninstall(bool apagarCanais)
        {
            // Tira o vigia agendado antes de fechar, senão ele reabre o programa no meio da remoção.
            UpdateUI("Removendo tarefas agendadas...", 5);
            RemoverTarefasAgendadas();
            ExecuteCommand("schtasks.exe", "/delete /tn \"\\OpenVSPE\\Atualizar\" /f");

            UpdateUI("Fechando o OpenVSPE...", 10);
            StopExistingProcesses();

            UpdateUI("Removendo serviço antigo...", 30);
            RemoverServicoAntigo();

            UpdateUI("Removendo atalhos e regra do firewall...", 50);
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            foreach (var atalho in new[] { Path.Combine(desktop, "OpenVSPE.lnk"), Path.Combine(desktop, "Reabrir OpenVSPE.lnk") })
                File.Delete(atalho);
            RemoverAtalhosInicializar();
            ExecuteCommand("netsh", "advfirewall firewall delete rule name=\"OpenVSPE TCP\"");

            UpdateUI("Apagando arquivos...", 70);
            if (Directory.Exists(_targetDir))
                Directory.Delete(_targetDir, true);

            string dados = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "OpenVSPE");
            if (apagarCanais && Directory.Exists(dados))
                Directory.Delete(dados, true);

            // Versões baixadas pela atualização automática.
            string atualizacao = Path.Combine(dados, "atualizacao");
            if (Directory.Exists(atualizacao))
                try { Directory.Delete(atualizacao, true); } catch { }

            UpdateUI("Concluído!", 100);
        }

        private async void btnInstall_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var vspAntigo = VspAntigo(remover: false);
                bool removerVspAntigo = vspAntigo.Count > 0 && PerguntaWindow.Perguntar(this,
                    "VSPE antigo encontrado",
                    "Este computador tem o VSPE antigo:",
                    vspAntigo,
                    "Ele disputa a balança e a impressora com o OpenVSPE. Desinstalar o VSPE antigo e tirar ele da inicialização do Windows?",
                    "Os canais salvos dele ficam guardados.",
                    textoSim: "Sim, remover");

                bool atualizando = btnUninstall.Visibility == Visibility.Visible;
                lblStatus.Text = atualizando ? "Atualizando o OpenVSPE..." : "Instalando o OpenVSPE...";
                MostrarProgresso();

                await Task.Run(() => PerformInstallation(removerVspAntigo));

                lblStatus.Text = atualizando ? "Atualização concluída!" : "Instalação concluída!";
                lblSubStatus.Text = "O OpenVSPE já está aberto. Ao fechar a janela, ele continua funcionando perto do relógio do Windows.";
                lblSubStatus.TextWrapping = TextWrapping.Wrap;
                lblSubStatus.TextTrimming = TextTrimming.None;
                lblPercentual.Visibility = Visibility.Collapsed;
                MostrarSoConcluir();

                if (!_abreComWindows)
                    PerguntaWindow.Avisar(this, "Instalar", "O OpenVSPE não vai abrir sozinho com o Windows.",
                        "Não foi possível criar a tarefa no Agendador do Windows.",
                        "Instale de novo. Se o aviso voltar, veja se o antivírus está bloqueando.");
            }
            catch (Exception ex)
            {
                lblStatus.Text = "Não foi possível instalar.";
                MostrarErro();
                PerguntaWindow.Avisar(this, "Instalar", "Não foi possível instalar.", "", ex.Message);
            }
        }

        private void PerformInstallation(bool removerVspAntigo)
        {
            UpdateUI("Verificando pré-requisitos (.NET 8)...", 5);
            CheckAndInstallDotNet8();

            UpdateUI("Parando processos anteriores...", 10);
            // Tira o vigia agendado antes de fechar, senão ele reabre o programa enquanto os arquivos são trocados.
            RemoverTarefasAgendadas();
            StopExistingProcesses();

            // Guarda o .vspe antes de remover o VSPE antigo: a tela traz os canais dele na primeira abertura.
            byte[]? vspeAntigo = LerVspeAntigo();

            if (removerVspAntigo)
            {
                UpdateUI("Removendo o VSPE antigo...", 15);
                VspAntigo(remover: true);
            }

            UpdateUI("Limpando diretórios de destino...", 20);
            if (Directory.Exists(_targetDir))
            {
                // Limpa UI e Service para garantir que não fiquem EXEs antigos (ex: OpenVSPE.UI.exe vs OpenVSPE_V1.1.7.exe)
                if (Directory.Exists(Path.Combine(_targetDir, "ui"))) 
                    Directory.Delete(Path.Combine(_targetDir, "ui"), true);
                if (Directory.Exists(Path.Combine(_targetDir, "service"))) 
                    Directory.Delete(Path.Combine(_targetDir, "service"), true);
            }

            Directory.CreateDirectory(_targetDir);
            Directory.CreateDirectory(Path.Combine(_targetDir, "ui"));
            Directory.CreateDirectory(Path.Combine(_targetDir, "service"));
            Directory.CreateDirectory(Path.Combine(_targetDir, "config"));
            Directory.CreateDirectory(Path.Combine(_targetDir, "logs"));
            GuardarVspeAntigo(vspeAntigo);

            // Versões baixadas pela atualização automática da 2.0.33 (que saiu). No modo silencioso
            // o próprio instalador está rodando de lá, e o script da 2.0.33 apaga a pasta no fim.
            if (!_silencioso)
            {
                string atualizacao = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "OpenVSPE", "atualizacao");
                try { if (Directory.Exists(atualizacao)) Directory.Delete(atualizacao, true); } catch { }
            }

            UpdateUI("Copiando arquivos do programa...", 40);
            string sourceDir = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule?.FileName) ?? "";
            
            // Lógica inteligente: verifica se está dentro da pasta DEPLOY ou se ela está ao lado
            string uiSource = Path.Combine(sourceDir, "ui");
            string serviceSource = Path.Combine(sourceDir, "service");

            if (!Directory.Exists(uiSource) || !Directory.Exists(serviceSource))
            {
                // Se não achou na pasta atual, tenta a subpasta DEPLOY (estilo anterior)
                string deployDir = Path.Combine(sourceDir, "DEPLOY");
                uiSource = Path.Combine(deployDir, "ui");
                serviceSource = Path.Combine(deployDir, "service");
            }

            if (!Directory.Exists(uiSource) || !Directory.Exists(serviceSource))
            {
                 throw new DirectoryNotFoundException("Arquivos de instalação (pastas 'ui' e 'service') não encontrados junto ao instalador.");
            }

            CopyFiles(uiSource, Path.Combine(_targetDir, "ui"));
            CopyFiles(serviceSource, Path.Combine(_targetDir, "service"));

            UpdateUI("Registrando serviço no Windows...", 70);
            RemoverServicoAntigo();

            UpdateUI("Configurando Firewall...", 85);
            ConfigureFirewall();

            UpdateUI("Criando atalhos...", 92);
            if (!_silencioso)
                CreateShortcut();
            AtualizarAtalhosDosUsuarios();

            UpdateUI("Configurando a abertura junto com o Windows...", 95);
            LigarAberturaAutomatica();
            _abreComWindows = ConfigurarTarefasAgendadas();
            if (_abreComWindows)
                RemoverAtalhosInicializar(); // Das versões até a 2.0.34: a tarefa \OpenVSPE\Iniciar ficou no lugar.
            else
                Registrar("ERRO: a tarefa que abre o OpenVSPE junto com o Windows não foi criada.");

            if (!_silencioso)
            {
                UpdateUI("Abrindo OpenVSPE...", 98);
                LaunchApp();
            }

            UpdateUI("Concluído!", 100);
        }

        private void LaunchApp()
        {
            try
            {
                // Tenta encontrar o executável com versão primeiro (OpenVSPE_V1.1.7.exe etc)
                string uiDir = Path.Combine(_targetDir, "ui");
                var files = Directory.GetFiles(uiDir, "OpenVSPE*.exe").ToList();
                
                // Priorização: qualquer coisa que contenha "_" ou "v" ou "V" e terminando em .exe
                string uiExe = files.Where(f => f.Contains("_v", StringComparison.OrdinalIgnoreCase) || f.Contains("_V", StringComparison.OrdinalIgnoreCase))
                                    .OrderByDescending(f => f)
                                    .FirstOrDefault();

                if (string.IsNullOrEmpty(uiExe))
                    uiExe = files.OrderByDescending(f => f).FirstOrDefault();

                if (string.IsNullOrEmpty(uiExe)) 
                    uiExe = Path.Combine(uiDir, "OpenVSPE.UI.exe");

                if (File.Exists(uiExe))
                {
                    // "--mostrar": abre a janela na tela, não só na bandeja, para o cliente ver o programa.
                    Process.Start(new ProcessStartInfo(uiExe)
                    {
                        UseShellExecute = true,
                        WorkingDirectory = uiDir,
                        Arguments = File.Exists(ArquivoVspeGuardado)
                            ? $"--mostrar {ArgumentoImportarVspe} \"{ArquivoVspeGuardado}\""
                            : "--mostrar"
                    });
                }
            }
            catch { }
        }

        private void UpdateUI(string status, double progress)
        {
            if (_silencioso)
            {
                Registrar(status);
                return;
            }

            Dispatcher.Invoke(() =>
            {
                lblSubStatus.Text = status;
                pbProgress.Value = progress;
                lblPercentual.Text = $"{progress:0}%";
            });
        }

        // Mesmo nome de Vigia.EventoFecharTela (o instalador não referencia o Core).
        private const string EventoFecharTela = "OpenVSPE_FecharTela_Evento";

        private void StopExistingProcesses()
        {
            int currentPid = Environment.ProcessId;

            // Primeiro pede para a tela fechar direito: tela encerrada à força deixa
            // ícone "fantasma" na bandeja (some só quando passam o mouse por cima).
            PedirParaTelaFechar(currentPid);

            for (int rodada = 0; rodada < 2; rodada++)
            {
                if (rodada > 0)
                {
                    // O vigia pode religar a tela durante a primeira rodada de encerramento.
                    Thread.Sleep(1000);
                }

                foreach (var processo in Process.GetProcesses())
                {
                    using (processo)
                    {
                        try
                        {
                            if (processo.Id != currentPid
                                && processo.ProcessName.StartsWith("OpenVSPE", StringComparison.OrdinalIgnoreCase))
                            {
                                processo.Kill();
                            }
                        }
                        catch { }
                    }
                }
            }

            // Para o serviço se existir
            try
            {
                using var sc = new ServiceController("OpenVSPE");
                if (sc.Status != ServiceControllerStatus.Stopped)
                {
                    sc.Stop();
                    // sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10));
                }
            }
            catch { }
        }

        private static void PedirParaTelaFechar(int currentPid)
        {
            try
            {
                using var evento = EventWaitHandle.OpenExisting(EventoFecharTela);
                evento.Set();
            }
            catch
            {
                return; // Tela fechada ou de versão antiga, sem o sinal: segue para o encerramento à força.
            }

            // Espera até 5 s as telas saírem sozinhas (o motor não tem ícone e é encerrado depois).
            var prazo = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < prazo)
            {
                bool telaAberta = false;
                foreach (var processo in Process.GetProcesses())
                {
                    using (processo)
                    {
                        try
                        {
                            if (processo.Id != currentPid
                                && processo.ProcessName.StartsWith("OpenVSPE", StringComparison.OrdinalIgnoreCase)
                                && !processo.ProcessName.Equals("OpenVSPE.Service", StringComparison.OrdinalIgnoreCase))
                            {
                                telaAberta = true;
                            }
                        }
                        catch { }
                    }
                }

                if (!telaAberta)
                    return;

                Thread.Sleep(200);
            }
        }

        private void CopyFiles(string source, string target)
        {
            if (!Directory.Exists(source)) return;
            foreach (string file in Directory.GetFiles(source, "*.*", SearchOption.AllDirectories))
            {
                string relPath = Path.GetRelativePath(source, file);
                string destPath = Path.Combine(target, relPath);
                string? destDir = Path.GetDirectoryName(destPath);
                if (destDir != null) Directory.CreateDirectory(destDir);
                File.Copy(file, destPath, true);
            }
        }

        private void RemoverServicoAntigo()
        {
            // Remove o serviço antigo (Session 0) pois agora o motor roda no User Session (Session 1) para evitar bug do CH340
            ExecuteCommand("sc.exe", "stop OpenVSPE");
            Thread.Sleep(1000);
            ExecuteCommand("sc.exe", "delete OpenVSPE");
            Thread.Sleep(1000);
        }

        // VSPE antigo: o VspeXMenu (versão anterior deste programa) e o Virtual Serial Ports Emulator da Eterlogic.
        // Eles abrem com o Windows e prendem as mesmas portas COM e TCP do OpenVSPE.
        private static bool EhVspAntigo(string? texto) =>
            texto != null && new[] { "VspeXMenu", "VSPEmulator", ".vspe" }.Any(m => texto.Contains(m, StringComparison.OrdinalIgnoreCase));

        // Devolve o que achou do VSPE antigo; com remover = true também desinstala e tira da inicialização do Windows.
        // Os canais do VspeXMenu (em ProgramData) ficam.
        private List<string> VspAntigo(bool remover)
        {
            var achados = new List<string>();
            if (remover)
            {
                ExecuteCommand("sc.exe", "stop VspeXMenu");
                ExecuteCommand("sc.exe", "delete VspeXMenu");
                ExecuteCommand("netsh", "advfirewall firewall delete rule name=\"VspeXMenu TCP\"");
                foreach (var processo in Process.GetProcesses())
                    using (processo)
                        try { if (EhVspAntigo(processo.ProcessName)) { processo.Kill(); processo.WaitForExit(3000); } } catch { }
            }

            var visoes = new[] { RegistryView.Registry64, RegistryView.Registry32 };

            // Virtual Serial Ports Emulator: roda o desinstalador dele.
            var desinstaladores = new HashSet<string>();
            foreach (var visao in visoes)
            {
                using var lista = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, visao).OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                foreach (var nome in lista?.GetSubKeyNames() ?? Array.Empty<string>())
                {
                    using var programa = lista!.OpenSubKey(nome);
                    // Versões antigas do VSPE gravam outro nome; o fabricante é sempre a Eterlogic.
                    if (programa?.GetValue("DisplayName") is not string titulo
                        || !(titulo.Contains("Serial Ports Emulator", StringComparison.OrdinalIgnoreCase)
                             || (programa.GetValue("Publisher") as string ?? "").Contains("Eterlogic", StringComparison.OrdinalIgnoreCase))
                        || programa.GetValue("UninstallString") is not string desinstalar || !desinstaladores.Add(desinstalar))
                        continue;
                    achados.Add(titulo);
                    if (!remover) continue;
                    // MSI: /I abre "alterar/reparar", /X remove. Sem reiniciar o PC no meio da instalação.
                    if (desinstalar.StartsWith("MsiExec", StringComparison.OrdinalIgnoreCase))
                        desinstalar = desinstalar.Replace("/I", "/X", StringComparison.OrdinalIgnoreCase) + " /qb /norestart";
                    ExecuteCommand("cmd.exe", $"/c \"{desinstalar}\"");
                }
            }

            // VspeXMenu: a pasta do programa.
            foreach (var pasta in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.GetEnvironmentVariable("ProgramW6432") }
                         .Where(p => !string.IsNullOrEmpty(p)).Select(p => Path.Combine(p!, "VspeXMenu")).Distinct().Where(Directory.Exists))
            {
                achados.Add(pasta);
                // Um arquivo que ficar travado não abre mais sozinho: não vale parar a instalação por ele.
                if (remover) try { Directory.Delete(pasta, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }

            // Atalhos na Inicialização e na Área de trabalho.
            var shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            foreach (var atalho in new[] { Environment.SpecialFolder.Startup, Environment.SpecialFolder.CommonStartup, Environment.SpecialFolder.Desktop, Environment.SpecialFolder.CommonDesktopDirectory }
                         .Select(Environment.GetFolderPath).Where(Directory.Exists).Distinct().SelectMany(p => Directory.GetFiles(p, "*.lnk")))
            {
                string? alvo = null;
                try { alvo = ((dynamic)shell).CreateShortcut(atalho).TargetPath; } catch { }
                if (!EhVspAntigo(alvo)) continue;
                achados.Add(atalho);
                if (remover) File.Delete(atalho);
            }

            // Inicialização pelo registro (chaves Run), sem atalho.
            foreach (var raiz in visoes.Select(v => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, v)).Append(Registry.CurrentUser))
            {
                using var run = raiz.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", remover);
                foreach (var nome in run?.GetValueNames() ?? Array.Empty<string>())
                {
                    if (!EhVspAntigo(run!.GetValue(nome) as string)) continue;
                    achados.Add($"{nome} (inicialização do Windows)");
                    if (remover) run.DeleteValue(nome, false);
                }
            }

            return achados.Distinct().ToList();
        }

        // Mesmo nome de Vigia.ArgumentoImportarVspe (o instalador não referencia o Core).
        private const string ArgumentoImportarVspe = "--importar-vspe";

        private string ArquivoVspeGuardado => Path.Combine(_targetDir, "config", "vspe-antigo.vspe");

        // O .vspe do VSPE antigo (Eterlogic): primeiro o que o atalho ou a chave Run abria com o Windows,
        // depois um .vspe solto na Área de trabalho ou em Documentos.
        private static byte[]? LerVspeAntigo()
        {
            var candidatos = new List<string>();
            var caminhoVspe = new Regex(@"[A-Za-z]:\\[^""<>|*?:]*?\.vspe\b", RegexOptions.IgnoreCase);

            try
            {
                var shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
                foreach (var atalho in new[] { Environment.SpecialFolder.Startup, Environment.SpecialFolder.CommonStartup, Environment.SpecialFolder.Desktop, Environment.SpecialFolder.CommonDesktopDirectory }
                             .Select(Environment.GetFolderPath).Where(Directory.Exists).Distinct().SelectMany(p => Directory.GetFiles(p, "*.lnk")))
                {
                    try
                    {
                        dynamic lnk = ((dynamic)shell).CreateShortcut(atalho);
                        string alvo = $"{(string)lnk.TargetPath} {(string)lnk.Arguments}";
                        candidatos.AddRange(caminhoVspe.Matches(alvo).Select(m => m.Value));
                    }
                    catch { }
                }
            }
            catch { }

            foreach (var raiz in new[] { RegistryView.Registry64, RegistryView.Registry32 }.Select(v => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, v)).Append(Registry.CurrentUser))
            {
                try
                {
                    using var run = raiz.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
                    foreach (var nome in run?.GetValueNames() ?? Array.Empty<string>())
                        candidatos.AddRange(caminhoVspe.Matches(run!.GetValue(nome) as string ?? "").Select(m => m.Value));
                }
                catch { }
            }

            foreach (var pasta in new[] { Environment.SpecialFolder.Desktop, Environment.SpecialFolder.CommonDesktopDirectory, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.CommonDocuments }
                         .Select(Environment.GetFolderPath).Where(Directory.Exists).Distinct())
            {
                try { candidatos.AddRange(Directory.GetFiles(pasta, "*.vspe").OrderByDescending(File.GetLastWriteTime)); } catch { }
            }

            foreach (var arquivo in candidatos.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    if (File.Exists(arquivo))
                        return File.ReadAllBytes(arquivo);
                }
                catch { }
            }
            return null;
        }

        // Sem VSPE antigo, apaga a cópia de uma instalação anterior para não importar canais velhos.
        private void GuardarVspeAntigo(byte[]? vspe)
        {
            try
            {
                if (vspe != null)
                    File.WriteAllBytes(ArquivoVspeGuardado, vspe);
                else if (File.Exists(ArquivoVspeGuardado))
                    File.Delete(ArquivoVspeGuardado);
            }
            catch { }
        }

        // Toda instalação deixa ligado "Abrir junto com o Windows" e "Reabrir sozinho se fechar".
        // Só mexe no arquivo se alguma estiver desligada: sem o campo, o padrão do programa já é ligado.
        // Grava no mesmo arquivo (sem trocar por outro) para manter as permissões dele.
        private void LigarAberturaAutomatica()
        {
            try
            {
                string arquivo = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "OpenVSPE", "channels.json");
                if (!File.Exists(arquivo) || JsonNode.Parse(File.ReadAllText(arquivo)) is not JsonObject config) return;

                bool mudou = false;
                foreach (var opcao in new[] { "abrirComWindows", "reabrirSozinho" })
                {
                    if (config[opcao]?.GetValueKind() != JsonValueKind.False) continue;
                    config[opcao] = true;
                    mudou = true;
                }

                if (mudou)
                    File.WriteAllText(arquivo, config.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex)
            {
                Registrar("Não deu para ligar a abertura automática na configuração: " + ex.Message);
            }
        }

        // Cria \OpenVSPE\Iniciar (abre no logon de qualquer usuário), \OpenVSPE\Vigia (reabre o OpenVSPE se cair) e \OpenVSPE\ReiniciarSpooler (destrava a fila).
        // Uma falha aqui não impede a instalação, mas devolve false para o instalador avisar.
        private bool ConfigurarTarefasAgendadas()
        {
            string script = Path.Combine(_targetDir, "service", "tarefas-openvspe.ps1");
            if (!File.Exists(script)) return false;

            for (int tentativa = 0; tentativa < 2; tentativa++)
            {
                ExecuteCommand("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -PastaInstalacao \"{_targetDir}\"");
                if (TarefaExiste("Iniciar") && TarefaExiste("Vigia")) return true;
            }
            return false;
        }

        private bool TarefaExiste(string nome) =>
            ExecuteCommand("schtasks.exe", $"/query /tn \"\\OpenVSPE\\{nome}\"") == 0;

        // Apaga o OpenVSPE.lnk da pasta Inicializar de todos os usuários.
        private static void RemoverAtalhosInicializar()
        {
            var pastas = PerfisDosUsuarios().Select(p => Path.Combine(p, PastaInicializarDoPerfil))
                .Append(Environment.GetFolderPath(Environment.SpecialFolder.Startup))
                .Append(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup));
            foreach (var pasta in pastas.Where(p => !string.IsNullOrEmpty(p)))
                try { File.Delete(Path.Combine(pasta, "OpenVSPE.lnk")); } catch { }
        }

        // \OpenVSPE\Atualizar (2.0.33) é apagada pelo tarefas-openvspe.ps1, no fim da instalação:
        // num PC na 2.0.33 é ela que está rodando este instalador.
        private void RemoverTarefasAgendadas()
        {
            ExecuteCommand("schtasks.exe", "/delete /tn \"\\OpenVSPE\\Iniciar\" /f");
            ExecuteCommand("schtasks.exe", "/delete /tn \"\\OpenVSPE\\Vigia\" /f");
            ExecuteCommand("schtasks.exe", "/delete /tn \"\\OpenVSPE\\ReiniciarSpooler\" /f");
        }

        private void ConfigureFirewall()
        {
            ExecuteCommand("netsh", "advfirewall firewall delete rule name=\"OpenVSPE TCP\"");
            ExecuteCommand("netsh", "advfirewall firewall add rule name=\"OpenVSPE TCP\" dir=in action=allow protocol=TCP localport=8899,9100-9200");
        }

        private void CreateShortcut()
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            string uiDir = Path.Combine(_targetDir, "ui");
            var files = Directory.GetFiles(uiDir, "OpenVSPE*.exe").ToList();

            string targetPath = files.Where(f => f.Contains("_v", StringComparison.OrdinalIgnoreCase) || f.Contains("_V", StringComparison.OrdinalIgnoreCase))
                                     .OrderByDescending(f => f)
                                     .FirstOrDefault();

            if (string.IsNullOrEmpty(targetPath))
                targetPath = files.OrderByDescending(f => f).FirstOrDefault();

            if (string.IsNullOrEmpty(targetPath))
                targetPath = Path.Combine(uiDir, "OpenVSPE.UI.exe");

            string iconPath = Path.Combine(_targetDir, @"ui\app.ico");
            string workDir = Path.GetDirectoryName(targetPath) ?? _targetDir;

            // 1. Atalho no Desktop
            string desktopShortcut = Path.Combine(desktop, "OpenVSPE.lnk");
            // "--mostrar": quem clica no atalho quer ver a janela. O início junto com o Windows (tarefa agendada) não usa, fica na bandeja.
            string psDesktop = $"$s=(New-Object -ComObject WScript.Shell).CreateShortcut('{desktopShortcut}'); $s.TargetPath='{targetPath}'; $s.Arguments='--mostrar'; $s.WorkingDirectory='{workDir}'; $s.IconLocation='{iconPath},0'; $s.Save()";
            ExecuteCommand("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -Command \"{psDesktop}\"");

            // 2. Apaga o atalho "Reabrir OpenVSPE" das versões 2.0.8 e 2.0.9: o vigia já reabre o programa sozinho
            try { File.Delete(Path.Combine(desktop, "Reabrir OpenVSPE.lnk")); } catch { }
        }

        private const string PastaInicializarDoPerfil = @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup";

        private static List<string> PerfisDosUsuarios()
        {
            var perfis = new List<string>();
            try
            {
                // O instalador é 32 bits: lê a lista de perfis do Windows de 64 bits quando for o caso.
                using var maquina = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,
                    Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
                using var lista = maquina.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList");
                foreach (var sid in lista?.GetSubKeyNames() ?? Array.Empty<string>())
                {
                    using var perfil = lista!.OpenSubKey(sid);
                    if (perfil?.GetValue("ProfileImagePath") is string caminho)
                        perfis.Add(Environment.ExpandEnvironmentVariables(caminho));
                }
            }
            catch { }
            return perfis;
        }

        // Quem instala pode ser outra conta (administrador ou SYSTEM), não a de quem usa o computador.
        // O exe da tela muda de nome a cada versão: corrige os atalhos OpenVSPE.lnk que já existem nos perfis.
        private void AtualizarAtalhosDosUsuarios()
        {
            string uiDir = Path.Combine(_targetDir, "ui");
            string? exe = Directory.GetFiles(uiDir, "OpenVSPE_V*.exe").OrderByDescending(f => f).FirstOrDefault();
            if (exe == null) return;
            string icone = Path.Combine(uiDir, "app.ico") + ",0";

            var perfis = PerfisDosUsuarios();
            string? publico = Environment.GetEnvironmentVariable("PUBLIC");
            if (!string.IsNullOrEmpty(publico)) perfis.Add(publico);

            var atalhos = new List<string>();
            foreach (var perfil in perfis.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists))
            {
                atalhos.Add(Path.Combine(perfil, "Desktop", "OpenVSPE.lnk"));
                atalhos.Add(Path.Combine(perfil, PastaInicializarDoPerfil, "OpenVSPE.lnk"));
                // Área de trabalho levada para o OneDrive.
                try { atalhos.AddRange(Directory.GetDirectories(perfil, "OneDrive*").Select(d => Path.Combine(d, "Desktop", "OpenVSPE.lnk"))); } catch { }
            }

            var shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            foreach (var atalho in atalhos.Where(File.Exists))
            {
                try
                {
                    dynamic lnk = ((dynamic)shell).CreateShortcut(atalho);
                    lnk.TargetPath = exe;
                    lnk.WorkingDirectory = uiDir;
                    lnk.IconLocation = icone;
                    lnk.Save();
                    Registrar("Atalho corrigido: " + atalho);
                }
                catch (Exception ex)
                {
                    Registrar($"Não deu para corrigir o atalho {atalho}: {ex.Message}");
                }
            }
        }

        // Devolve o código de saída, ou -1 se o comando não terminou em 30 s.
        private int ExecuteCommand(string fileName, string args)
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = args,
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using var proc = Process.Start(psi);
            return proc != null && proc.WaitForExit(30000) ? proc.ExitCode : -1;
        }

        private void CheckAndInstallDotNet8()
        {
            if (IsDotNet8Installed()) return;

            UpdateUI("Baixando .NET 8 Desktop Runtime...", 5);
            string url = "https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe";
            string tempFile = Path.Combine(Path.GetTempPath(), "dotnet8_runtime_setup.exe");

            try
            {
                using (var client = new System.Net.WebClient())
                {
                    client.DownloadFile(url, tempFile);
                }

                UpdateUI("Instalando .NET 8 (Aguarde)...", 7);
                var psi = new ProcessStartInfo(tempFile, "/quiet /norestart")
                {
                    UseShellExecute = true,
                    Verb = "runas"
                };
                var process = Process.Start(psi);
                process?.WaitForExit();
            }
            catch (Exception ex)
            {
                throw new Exception("Falha ao baixar/instalar o .NET 8 Runtime. Por favor, instale manualmente em aka.ms/dotnet8", ex);
            }
            finally
            {
                if (File.Exists(tempFile)) try { File.Delete(tempFile); } catch { }
            }
        }

        private bool IsDotNet8Installed()
        {
            try
            {
                var psi = new ProcessStartInfo("dotnet", "--list-runtimes")
                {
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var process = Process.Start(psi);
                string output = process?.StandardOutput.ReadToEnd() ?? "";
                process?.WaitForExit();
                return output.Contains("Microsoft.WindowsDesktop.App 8.0");
            }
            catch
            {
                // Se der erro, assume que não tem e tenta instalar
                return false;
            }
        }

        private void btnCancel_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
