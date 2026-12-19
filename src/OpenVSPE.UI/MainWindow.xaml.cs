using System.Net;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using OpenVSPE.Core;
using OpenVSPE.Core.Configuration;
using OpenVSPE.Core.Impressora;
using OpenVSPE.Core.Models;
using OpenVSPE.Core.Networking;
using OpenVSPE.UI.Services;
using Path = System.IO.Path;

using System.Collections.ObjectModel;
using System.Text.Json;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace OpenVSPE.UI
{
    /// <summary>
    /// Janela principal do OpenVSPE - estilo VSPE com toolbar, lista e logs.
    /// Minimiza para o system tray (bandeja do sistema).
    /// </summary>
    public partial class MainWindow : Window
    {
        private readonly ConfigManager _configManager;
        private readonly AppConfig _config;
        private readonly DispatcherTimer _statusTimer;
        private System.Windows.Forms.NotifyIcon? _trayIcon;
        private readonly ObservableCollection<CanalItem> _canalItems = new();
        private bool _configuracoesAbertas;

        // Alerta de mudança de IP
        private readonly DetectorMudancaIp _detectorIp;
        private readonly DispatcherTimer _ipTimer;
        private AlertaIpWindow? _alertaIp;

        // Aviso de problema na impressora (offline, sem papel, erro, fila travada)
        private readonly AvisoImpressora _avisoImpressora = new();
        private readonly LeitorEventosImpressora _eventosImpressora = new();
        private AlertaImpressoraWindow? _alertaImpressora;

        public MainWindow()
        {
            InitializeComponent();
            barraStatus.IpClicado += (_, _) => CopiarIp();
            _configManager = new ConfigManager();
            _config = _configManager.Carregar();

            // Título dinâmico — lê versão do assembly automaticamente
            var ver = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            this.Title = $"OpenVSPE v{ver?.Major}.{ver?.Minor}.{ver?.Build}";

            AtualizarLista();
            lstCanais.ItemsSource = _canalItems;

            // Antes de pôr o ícone, apaga os ícones mortos de cópias encerradas à força.
            _ = Task.Run(() => LimpezaBandeja.TirarIconesMortos());

            // Configura o system tray icon
            ConfigurarTrayIcon();

            // Vigia o IP local: mostra no status bar e alerta em tela cheia se ele mudar.
            _detectorIp = new DetectorMudancaIp(_config.IpConhecido);
            _ipTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _ipTimer.Tick += (s, e) => VerificarIpLocal();
            _ipTimer.Start();
            System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged +=
                (s, e) => Dispatcher.BeginInvoke(new Action(VerificarIpLocal));
            VerificarIpLocal();

            // Temporizador para atualizar o estado dos canais e vigiar o motor.
            _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _statusTimer.Tick += async (s, e) => await SincronizarTudoAsync();
            _statusTimer.Start();
            _ = SincronizarTudoAsync();

            // Outra cópia aberta pelo atalho pede para esta aparecer.
            EscutarPedidoParaMostrar();

            // Instalador e Reabrir_OpenVSPE.bat pedem para fechar direito antes de encerrar à força.
            EscutarPedidoParaFechar();

            if (Environment.GetCommandLineArgs().Contains(Vigia.ArgumentoMostrarTela))
            {
                // Instalador e atalho da área de trabalho: abre visível, para o cliente ver o programa.
                Dispatcher.BeginInvoke(new Action(() => MostrarJanela(trazerParaFrente: true)),
                    DispatcherPriority.ApplicationIdle);
            }
            else
            {
                // Início junto com o Windows: fica só na bandeja.
                this.WindowState = WindowState.Minimized;
                this.ShowInTaskbar = false;
                this.Hide();
            }
        }

        private void EscutarPedidoParaMostrar()
        {
            EventWaitHandle evento;
            try
            {
                evento = new EventWaitHandle(false, EventResetMode.AutoReset, Vigia.EventoMostrarTela);
            }
            catch
            {
                return; // Sem o sinal, o atalho só mostra o aviso "já está em execução".
            }

            var escuta = new Thread(() =>
            {
                while (evento.WaitOne())
                    Dispatcher.BeginInvoke(new Action(() => MostrarJanela(trazerParaFrente: true)));
            })
            {
                IsBackground = true,
                Name = "OpenVSPE pedido para mostrar"
            };
            escuta.Start();
        }

        private void EscutarPedidoParaFechar()
        {
            EventWaitHandle evento;
            try
            {
                evento = new EventWaitHandle(false, EventResetMode.AutoReset, Vigia.EventoFecharTela);
            }
            catch
            {
                return; // Sem o sinal, quem pediu encerra à força e o ícone sai na próxima abertura.
            }

            var escuta = new Thread(() =>
            {
                if (evento.WaitOne())
                    Dispatcher.BeginInvoke(new Action(EncerrarPorPedido));
            })
            {
                IsBackground = true,
                Name = "OpenVSPE pedido para fechar"
            };
            escuta.Start();
        }

        // Pedido do instalador/reparo: fecha mesmo com "Reabrir sozinho" ligado (quem pediu reabre depois).
        private void EncerrarPorPedido()
        {
            _statusTimer.Stop();
            TirarIconeDaBandeja();
            System.Windows.Application.Current.Shutdown();
        }

        /// <summary>Remove o ícone da bandeja. Chamado em toda saída, inclusive por erro.</summary>
        public void TirarIconeDaBandeja()
        {
            try
            {
                if (_trayIcon != null)
                {
                    _trayIcon.Visible = false;
                    _trayIcon.Dispose();
                    _trayIcon = null;
                }
            }
            catch
            {
                // Saindo de qualquer jeito: não deixa um erro aqui impedir o fechamento.
            }
        }

        private bool _isSyncing;

        private async Task SincronizarTudoAsync()
        {
            // Verifica o motor mesmo quando uma consulta de estado ainda está em andamento.
            try
            {
                if (_config.ReabrirSozinho
                    && !Vigia.MotorAberto()
                    && Vigia.AbrirMotor(AppDomain.CurrentDomain.BaseDirectory))
                {
                    AdicionarLog("Motor reaberto pelo vigia");
                }
            }
            catch (Exception ex)
            {
                AdicionarLog($"Erro ao verificar o motor do OpenVSPE: {ex.Message}");
            }

            if (_isSyncing) return;
            _isSyncing = true;
            try
            {
                await VerificarStatusServicoAsync();
                await AtualizarStatusCanaisAsync();
            }
            finally
            {
                _isSyncing = false;
            }
        }

        private void ConfigurarTrayIcon()
        {
            // Carrega o icone do recurso embutido
            System.Drawing.Icon? icon = null;
            var icoPath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
            if (System.IO.File.Exists(icoPath))
            {
                icon = new System.Drawing.Icon(icoPath);
            }
            else
            {
                // Fallback: usa icone padrao da aplicacao
                icon = System.Drawing.SystemIcons.Application;
            }

            _trayIcon = new System.Windows.Forms.NotifyIcon
            {
                Icon = icon,
                Text = "OpenVSPE - Serial/TCP Bridge",
                Visible = true
            };

            // Menu de contexto do tray
            var menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add("Abrir OpenVSPE", null, (s, e) => MostrarJanela());
            menu.Items.Add("Configurações", null, (s, e) =>
            {
                MostrarJanela();
                AbrirConfiguracoes();
            });
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add("Sair", null, (s, e) => FecharAplicacao());
            _trayIcon.ContextMenuStrip = menu;

            // Duplo clique abre a janela
            _trayIcon.DoubleClick += (s, e) => MostrarJanela();
        }

        private void MostrarJanela(bool trazerParaFrente = false)
        {
            this.Show();
            this.WindowState = WindowState.Normal;
            this.ShowInTaskbar = true;

            if (trazerParaFrente)
            {
                // O Windows às vezes deixa a janela atrás de outra; "Topmost" por um instante a traz para frente.
                this.Topmost = true;
                this.Activate();
                this.Topmost = false;
            }

            this.Activate();
        }

        private void FecharAplicacao()
        {
            if (_config.ReabrirSozinho)
            {
                AvisoWindow.Mostrar(this, TipoAviso.Info, "Fechar o OpenVSPE",
                    "O OpenVSPE está protegido contra fechamento.",
                    texto: "Para fechar, desligue “Reabrir sozinho se fechar” em Configurações.");
                return;
            }

            TirarIconeDaBandeja();
            System.Windows.Application.Current.Shutdown();
        }

        private void AbrirConfiguracoes()
        {
            if (_configuracoesAbertas)
                return;

            _configuracoesAbertas = true;
            try
            {
                if (SenhaTecnico.TemSenha(_config.SenhaTecnico))
                {
                    var acesso = new SenhaDialog { Owner = this };
                    if (acesso.ShowDialog() != true)
                        return;

                    if (!SenhaTecnico.Conferir(acesso.Senha, _config.SenhaTecnico))
                    {
                        AvisoWindow.Mostrar(this, TipoAviso.Erro, "Configurações", "Senha incorreta.");
                        return;
                    }
                }

                var configuracoes = new ConfiguracoesDialog(_config, _configManager) { Owner = this };
                configuracoes.ShowDialog();
                if (configuracoes.CanaisImportados)
                {
                    AtualizarLista();
                    _ = NotificarServico("reload");
                }
            }
            finally
            {
                _configuracoesAbertas = false;
            }
        }

        // Minimizar para tray ao fechar a janela (X)
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            e.Cancel = true; // Nao fecha, minimiza
            this.WindowState = WindowState.Minimized;
            this.ShowInTaskbar = false;
            this.Hide();
        }

        // Minimizar para tray ao minimizar
        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            if (WindowState == WindowState.Minimized)
            {
                this.ShowInTaskbar = false;
                this.Hide();
            }
        }

        private void AtualizarLista()
        {
            _canalItems.Clear();
            foreach (var c in _config.Canais)
            {
                _canalItems.Add(new CanalItem
                {
                    Id = c.Id,
                    Titulo = c.Nome,
                    Tipo = c.Tipo == ChannelType.Serial ? "TcpServer" : "PrinterRAW",
                    Status = "Loading...",
                    ColorStatus = System.Windows.Media.Brushes.Gray,
                    Conexoes = 0
                });
            }
        }

        private async Task AtualizarStatusCanaisAsync()
        {
            try
            {
                var json = await PipeClient.EnviarComandoAsync("status");
                if (string.IsNullOrEmpty(json) || json.StartsWith("ERRO")) return;

                // Debug: para vermos o que o servico retorna
                // AdicionarLog($"Debug Status: {json}"); 

                var statuses = JsonSerializer.Deserialize<Dictionary<string, ChannelStatusInfo>>(json);
                if (statuses == null) return;

                MostrarEventosImpressora(statuses);
                AtualizarAvisoImpressora(statuses);

                foreach (var item in _canalItems)
                {
                    if (statuses.TryGetValue(item.Id, out var info))
                    {
                        item.Status = info.Status switch
                        {
                            ChannelStatus.Ativo => "Ready",
                            ChannelStatus.Parado => "Pausado",
                            ChannelStatus.Erro => "Erro",
                            ChannelStatus.Iniciando => "Iniciando",
                            ChannelStatus.Reconectando => "Reconectando",
                            _ => "Unknown"
                        };

                        item.ColorStatus = info.Status switch
                        {
                            ChannelStatus.Ativo => System.Windows.Media.Brushes.LimeGreen,
                            ChannelStatus.Parado => System.Windows.Media.Brushes.OrangeRed,
                            ChannelStatus.Erro => System.Windows.Media.Brushes.Orange,
                            ChannelStatus.Iniciando => System.Windows.Media.Brushes.Yellow,
                            ChannelStatus.Reconectando => System.Windows.Media.Brushes.Cyan,
                            _ => System.Windows.Media.Brushes.Gray
                        };

                        if (info.Status == ChannelStatus.Ativo && info.Impressora != ProblemaImpressora.Nenhum)
                        {
                            item.Status = AvisoImpressora.Curto(info.Impressora);
                            item.ColorStatus = System.Windows.Media.Brushes.Orange;
                        }

                        item.Conexoes = info.Conexoes;
                    }
                    else
                    {
                        item.Status = "Pausado";
                        item.ColorStatus = System.Windows.Media.Brushes.OrangeRed;
                    }
                }
            }
            catch { }
        }

        // ===== TOOLBAR =====

        private void btnNovo_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new ChannelDialog { Owner = this };
            if (dlg.ShowDialog() == true && dlg.Resultado != null)
            {
                _config.Canais.Add(dlg.Resultado);
                _configManager.Salvar(_config);
                AtualizarLista();
                AdicionarLog($"Canal criado: {dlg.Resultado.Nome}");
                NotificarServico("reload");
                var ipCopiado = CopiarIp();
                AvisarCanalSalvo(dlg.Resultado.Nome, novo: true, ipCopiado);
            }
        }

        private void btnEditar_Click(object sender, RoutedEventArgs e)
        {
            if (lstCanais.SelectedItem is not CanalItem item) return;

            var config = _config.Canais.FirstOrDefault(c => c.Id == item.Id);
            if (config == null) return;

            var dlg = new ChannelDialog(config) { Owner = this };
            if (dlg.ShowDialog() == true && dlg.Resultado != null)
            {
                dlg.Resultado.Id = config.Id;
                var idx = _config.Canais.FindIndex(c => c.Id == config.Id);
                if (idx >= 0) _config.Canais[idx] = dlg.Resultado;
                _configManager.Salvar(_config);
                AtualizarLista();
                AdicionarLog($"Canal editado: {dlg.Resultado.Nome}");
                NotificarServico("reload");
                var ipCopiado = CopiarIp();
                AvisarCanalSalvo(dlg.Resultado.Nome, novo: false, ipCopiado);
            }
        }

        // ===== COPIAR IP =====

        // Copia o IP da barra (só o número, ex.: 192.168.3.100) para colar no portal.
        // Registra no log e devolve o IP copiado (null se não copiou), para o aviso de canal salvo mostrar.
        private string? CopiarIp()
        {
            var ip = barraStatus.Ip.Trim();
            if (!IpLocal.PodeCopiar(ip))
            {
                AdicionarLog("IP ainda não identificado. Nada foi copiado.");
                return null;
            }

            // Outro programa pode estar usando a área de transferência; tenta algumas vezes.
            for (var tentativa = 1; tentativa <= 5; tentativa++)
            {
                try
                {
                    System.Windows.Clipboard.SetDataObject(ip, true);
                    AdicionarLog($"IP {ip} copiado.");
                    return ip;
                }
                catch (System.Runtime.InteropServices.COMException) when (tentativa < 5)
                {
                    Thread.Sleep(50);
                }
                catch (Exception ex)
                {
                    AdicionarLog($"Não foi possível copiar o IP: {ex.Message}");
                    return null;
                }
            }
            return null;
        }

        // O OK do cadastro já grava o canal. Muita gente clicava em OK e depois em Salvar
        // achando que precisava; o aviso mostra que já foi salvo.
        private void AvisarCanalSalvo(string nome, bool novo, string? ipCopiado)
        {
            AvisoWindow.Mostrar(this, TipoAviso.Sucesso,
                novo ? "Canal cadastrado" : "Canal alterado",
                novo ? "Canal cadastrado com sucesso:" : "Alterações salvas com sucesso:",
                new[] { nome }, ipCopiado: ipCopiado);
        }

        private void btnRemover_Click(object sender, RoutedEventArgs e)
        {
            if (lstCanais.SelectedItem is not CanalItem item) return;

            var config = _config.Canais.FirstOrDefault(c => c.Id == item.Id);
            if (config == null) return;

            if (AvisoWindow.Confirmar(this, "Remover canal", "Deseja remover este canal?",
                new[] { config.Nome }, "Esta ação não pode ser desfeita.", "Remover"))
            {
                _config.Canais.Remove(config);
                _configManager.Salvar(_config);
                AtualizarLista();
                AdicionarLog($"Canal removido: {config.Nome}");
                NotificarServico("reload");
            }
        }

        private async void btnTestar_Click(object sender, RoutedEventArgs e)
        {
            if (lstCanais.SelectedItem is not CanalItem item) return;

            var config = _config.Canais.FirstOrDefault(c => c.Id == item.Id);
            if (config == null) return;

            if (config.Tipo == ChannelType.Serial)
            {
                await TestarCanalSerialAsync(config);
                return;
            }

            if (string.IsNullOrEmpty(config.NomeImpressora))
            {
                AvisoWindow.Mostrar(this, TipoAviso.Erro, "Teste de impressão", "O nome da impressora não está configurado neste canal.",
                    texto: "Clique em Editar e escolha a impressora.");
                return;
            }

            try
            {
                var text = $"--- TESTE DE IMPRESSAO OpenVSPE ---\n\nCanal: {config.Nome}\nData: {DateTime.Now:dd/MM/yyyy HH:mm:ss}\n\nImpressora configurada corretamente!\n\n\n\n\n\x1B\x69"; 
                var data = System.Text.Encoding.ASCII.GetBytes(text); 

                if (config.NomeImpressora == "SCREEN")
                {
                    var tempPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"openvspe_teste_{Guid.NewGuid():N}.txt");
                    System.IO.File.WriteAllBytes(tempPath, data);
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "notepad.exe",
                        Arguments = tempPath,
                        UseShellExecute = true
                    });
                    AdicionarLog($"Teste de impressao enviado para a TELA (Notepad).");
                }
                else
                {
                    bool sucesso = OpenVSPE.Printing.RawPrinterHelper.SendRawData(config.NomeImpressora, data, "Teste OpenVSPE");
                    if (sucesso)
                    {
                        AdicionarLog($"Teste enviado com sucesso para {config.NomeImpressora}.");
                        AvisoWindow.Mostrar(this, TipoAviso.Sucesso, "Teste de impressão", "Teste enviado para a impressora:",
                            new[] { config.NomeImpressora }, "Verifique se o papel saiu impresso.");
                    }
                }
            }
            catch (Exception ex)
            {
                AdicionarLog($"Erro no teste de impressao: {ex.Message}");
                AvisoWindow.Mostrar(this, TipoAviso.Erro, "Teste de impressão", "Não consegui enviar o teste para a impressora.",
                    texto: "Verifique se o nome da impressora está exatamente igual ao do Painel de Controle. Se não resolver, tire o cabo USB, espere 5 segundos e coloque de novo.",
                    nota: ex.Message);
            }
        }

        private async Task TestarCanalSerialAsync(ChannelConfig config)
        {
            // Só fala em "balança" quando o canal está marcado como balança; senão é um aparelho serial qualquer.
            bool balanca = config.IsBalanca;
            string titulo = balanca ? "Teste da balança" : "Teste do canal serial";
            string aparelho = balanca ? "A balança" : $"O aparelho na {config.PortaCom}";

            Cursor = System.Windows.Input.Cursors.Wait;
            try
            {
                var leitura = await TesteBalanca.LerAsync(config.IpEscuta, config.PortaTcp);
                if (leitura.Count == 0)
                {
                    AdicionarLog($"{titulo} {config.Nome}: sem resposta.");
                    AvisoWindow.Mostrar(this, TipoAviso.Atencao, titulo, $"{aparelho} do canal {config.Nome} não respondeu em 3 segundos.",
                        texto: $"Confira o cabo, a porta {config.PortaCom} e a velocidade ({config.BaudRate}) do canal.");
                    return;
                }

                AdicionarLog($"{titulo} {config.Nome}: {string.Join(" | ", leitura)}");
                // A balança manda códigos (NNNN, IIII, SSSS) no lugar do peso: mostra o que querem dizer.
                if (balanca && TesteBalanca.Interpretar(leitura) is { } codigo)
                {
                    AvisoWindow.Mostrar(this, TipoAviso.Atencao, titulo, codigo.Mensagem, texto: codigo.Dica, nota: $"Leitura: {string.Join(" | ", leitura)}");
                    return;
                }

                string cabecalho = balanca ? $"Peso lido da balança {config.Nome}" : $"Dados recebidos da {config.PortaCom} no canal {config.Nome}";
                AvisoWindow.Mostrar(this, TipoAviso.Sucesso, titulo, $"{cabecalho}:", leitura);
            }
            catch (Exception ex)
            {
                AdicionarLog($"Erro no {titulo.ToLower()}: {ex.Message}");
                AvisoWindow.Mostrar(this, TipoAviso.Erro, titulo, $"Não consegui ligar no canal {config.Nome} (porta TCP {config.PortaTcp}).",
                    texto: "Veja se o canal está iniciado, com o ícone verde.", nota: ex.Message);
            }
            finally
            {
                Cursor = System.Windows.Input.Cursors.Arrow;
            }
        }

        private async void btnReparar_Click(object sender, RoutedEventArgs e)
        {
            if (lstCanais.SelectedItem is not CanalItem item)
            {
                AvisoWindow.Mostrar(this, TipoAviso.Atencao, "Reparar balança", "Selecione um canal de balança para reparar.");
                return;
            }

            var config = _config.Canais.FirstOrDefault(c => c.Id == item.Id);
            if (config == null || config.Tipo != ChannelType.Serial)
            {
                AvisoWindow.Mostrar(this, TipoAviso.Atencao, "Reparar balança", "Esta função é só para canais de balança (Serial).");
                return;
            }

            if (!AvisoWindow.Confirmar(this, "Reparar balança", "Fazer o reparo forçado na porta:",
                new[] { config.PortaCom }, "O dispositivo será removido do Windows e instalado de novo automaticamente.",
                "Reparar", TipoAviso.Atencao)) return;

            Cursor = System.Windows.Input.Cursors.Wait;
            try
            {
                string port = config.PortaCom;
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string batPath = System.IO.Path.Combine(baseDir, "reparar_balanca.bat");
                
                // Tenta encontrar em subpastas se necessario
                if (!System.IO.File.Exists(batPath))
                    batPath = System.IO.Path.Combine(baseDir, "ui", "reparar_balanca.bat");

                AdicionarLog($"[DEBUG] Caminho do script: {batPath}");

                if (!System.IO.File.Exists(batPath))
                {
                    throw new Exception($"Script de reparo nao encontrado em: {batPath}");
                }

                // COMANDO NUCLEAR FINAL: Usa o 'start' do CMD que forca a abertura da janela
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = $"/c start \"Reparo de Balanca\" /d \"{System.IO.Path.GetDirectoryName(batPath)}\" reparar_balanca.bat {port}",
                    UseShellExecute = true,
                    Verb = "runas"
                };

                AdicionarLog($"[REPARO] Disparando script externo para {port}...");
                var proc = System.Diagnostics.Process.Start(psi);
                if (proc != null)
                {
                    await proc.WaitForExitAsync();
                    AdicionarLog($"[REPARO] Processo de reparo finalizado.");
                    AvisoWindow.Mostrar(this, TipoAviso.Sucesso, "Reparar balança", "O reparo foi enviado.",
                        texto: "Verifique se a janela do PowerShell abriu e se a balança voltou a funcionar.");
                }
            }
            catch (Exception ex)
            {
                AdicionarLog($"[ERRO REPARO] {ex.Message}");
                AvisoWindow.Mostrar(this, TipoAviso.Erro, "Reparar balança", "Não foi possível fazer o reparo.", nota: ex.Message);
            }
            finally
            {
                Cursor = System.Windows.Input.Cursors.Arrow;
            }
        }

        private void btnLogs_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var logPath = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "OpenVSPE", "logs");
                if (!System.IO.Directory.Exists(logPath)) System.IO.Directory.CreateDirectory(logPath);
                System.Diagnostics.Process.Start("explorer.exe", logPath);
            }
            catch (Exception ex)
            {
                AvisoWindow.Mostrar(this, TipoAviso.Erro, "Logs", "Não foi possível abrir a pasta de logs.", nota: ex.Message);
            }
        }

        private void btnSalvar_Click(object sender, RoutedEventArgs e)
        {
            _configManager.Salvar(_config);
            AdicionarLog("Configuracao salva.");
        }

        private void btnConfiguracoes_Click(object sender, RoutedEventArgs e)
        {
            AbrirConfiguracoes();
        }

        private async void btnIniciarTodos_Click(object sender, RoutedEventArgs e)
        {
            AdicionarLog("Iniciando todos os canais...");
            await NotificarServico("start");
        }

        private async void btnPararTodos_Click(object sender, RoutedEventArgs e)
        {
            AdicionarLog("Parando todos os canais...");
            await NotificarServico("stop");
        }

        private void lstCanais_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            btnEditar_Click(sender, e);
        }

        // ===== SERVICO =====

        private async Task VerificarStatusServicoAsync()
        {
            try
            {
                var disponivel = await PipeClient.ServicoDisponivelAsync();
                barraStatus.MostrarServico(disponivel);
            }
            catch
            {
                barraStatus.MostrarServico(null);
            }
        }

        private async Task NotificarServico(string comando)
        {
            try
            {
                var resp = await PipeClient.EnviarComandoAsync(comando);
                AdicionarLog($"Servico: {resp}");
            }
            catch (Exception ex)
            {
                AdicionarLog($"Erro ao comunicar com servico: {ex.Message}");
            }
        }

        // ===== LOG =====

        private void AdicionarLog(string msg) => AdicionarLog(msg, DateTime.Now);

        private void AdicionarLog(string msg, DateTime hora)
        {
            var ts = hora.ToString("dd/MM/yyyy HH:mm:ss");
            txtLog.AppendText($"({ts}) {msg}\n");
            txtLog.ScrollToEnd();
        }

        // ===== ALERTA DE MUDANÇA DE IP =====

        private void VerificarIpLocal()
        {
            try
            {
                var ips = IpLocal.ListarIps();
                var principal = IpLocal.ObterIpPrincipal();
                barraStatus.MostrarIp(principal ?? ips.FirstOrDefault() ?? "0.0.0.0");

                switch (_detectorIp.Verificar(ips, principal, DateTime.Now))
                {
                    case EstadoIpLocal.Registrado:
                        GravarIpConhecido(_detectorIp.IpConhecido!);
                        AdicionarLog($"IP deste computador registrado: {_detectorIp.IpConhecido}");
                        break;

                    case EstadoIpLocal.Igual:
                        if (_alertaIp is not null)
                        {
                            // O IP antigo voltou: fecha o aviso sem trocar o IP conhecido.
                            var alerta = _alertaIp;
                            _alertaIp = null;
                            alerta.Close();
                            AdicionarLog($"O IP {_detectorIp.IpConhecido} voltou. Aviso fechado.");
                        }
                        break;

                    case EstadoIpLocal.Mudou:
                        TratarMudancaIp(_detectorIp.IpConhecido!, _detectorIp.IpNovo!);
                        break;
                }
            }
            catch (Exception ex)
            {
                AdicionarLog($"Erro ao verificar o IP local: {ex.Message}");
            }
        }

        private void TratarMudancaIp(string ipAnterior, string ipNovo)
        {
            if (!_config.AlertarMudancaIp)
            {
                // Alerta desligado pelo técnico: só acompanha o IP novo, sem incomodar.
                AceitarIpNovo(ipNovo, $"IP mudou de {ipAnterior} para {ipNovo} (alerta desligado em Configurações).");
                return;
            }

            if (_alertaIp is not null)
            {
                _alertaIp.AtualizarIps(ipAnterior, ipNovo);
                return;
            }

            AdicionarLog($"ATENÇÃO: o IP deste computador mudou de {ipAnterior} para {ipNovo}. Chame o suporte.");
            var alerta = new AlertaIpWindow(ipAnterior, ipNovo);
            alerta.Closed += (s, e) =>
            {
                // Fechado pelo próprio OpenVSPE porque o IP antigo voltou: nada a aceitar.
                if (!ReferenceEquals(_alertaIp, alerta))
                    return;

                // Fechado por alguém (o técnico, ao atender): aceita o IP atual como o correto.
                _alertaIp = null;
                var ipAceito = _detectorIp.IpNovo ?? ipNovo;
                AceitarIpNovo(ipAceito, $"Aviso de IP fechado. IP aceito: {ipAceito}.");
            };
            _alertaIp = alerta;
            alerta.Show();
        }

        // ===== AVISO DE PROBLEMA NA IMPRESSORA =====

        /// <summary>Mostra no log os passos que o motor fez sozinho (reimprimir, Spooler, destravou ou não).</summary>
        private void MostrarEventosImpressora(Dictionary<string, ChannelStatusInfo> statuses)
        {
            foreach (var (id, info) in statuses)
            {
                if (info.EventosImpressora is null)
                    continue;

                foreach (var evento in _eventosImpressora.Novos(id, info.EventosImpressora, DateTime.Now))
                    AdicionarLog(evento.Texto, evento.Hora);
            }
        }

        private void AtualizarAvisoImpressora(Dictionary<string, ChannelStatusInfo> statuses)
        {
            var problemas = new Dictionary<string, ProblemaImpressora>();
            if (_config.AlertarImpressora)
            {
                foreach (var (id, info) in statuses)
                {
                    if (info.Status == ChannelStatus.Ativo)
                        problemas[id] = info.Impressora;
                }
            }

            var escolhido = _avisoImpressora.Escolher(problemas);
            if (escolhido is null)
            {
                if (_alertaImpressora is not null)
                {
                    // Problema resolvido (ou aviso desligado): fecha sem marcar como dispensado.
                    var alerta = _alertaImpressora;
                    _alertaImpressora = null;
                    alerta.Close();
                    AdicionarLog("Aviso da impressora fechado.");
                }
                return;
            }

            var (canal, problema) = escolhido.Value;
            if (_alertaImpressora is not null && _alertaImpressora.Canal == canal && _alertaImpressora.Problema == problema)
                return;

            var nomeImpressora = _config.Canais.FirstOrDefault(c => c.Id == canal)?.NomeImpressora ?? string.Empty;
            AdicionarLog($"ATENÇÃO: {AvisoImpressora.Titulo(problema)} ({nomeImpressora})");

            if (_alertaImpressora is null)
            {
                var novo = new AlertaImpressoraWindow();
                novo.Closed += (s, e) =>
                {
                    // Fechado pelo próprio OpenVSPE: nada a fazer.
                    if (!ReferenceEquals(_alertaImpressora, novo))
                        return;

                    // Fechado por alguém: não mostra de novo enquanto o problema for o mesmo.
                    _alertaImpressora = null;
                    _avisoImpressora.Dispensar(novo.Canal, novo.Problema);
                };
                _alertaImpressora = novo;
                novo.Mostrar(canal, problema, nomeImpressora);
                novo.Show();
            }
            else
            {
                _alertaImpressora.Mostrar(canal, problema, nomeImpressora);
            }
        }

        private void AceitarIpNovo(string ip, string mensagem)
        {
            _detectorIp.Aceitar(ip);
            GravarIpConhecido(ip);
            AdicionarLog(mensagem);
        }

        private void GravarIpConhecido(string ip)
        {
            _config.IpConhecido = ip;
            try
            {
                _configManager.Salvar(_config);
            }
            catch (Exception ex)
            {
                AdicionarLog($"Não foi possível gravar o IP conhecido: {ex.Message}");
            }
        }
    }

    public class CanalItem : INotifyPropertyChanged
    {
        public string Id { get; set; } = "";
        public string Titulo { get; set; } = "";
        public string Tipo { get; set; } = "";

        private string _status = "";
        public string Status
        {
            get => _status;
            set { _status = value; OnPropertyChanged(); }
        }

        private System.Windows.Media.Brush _colorStatus = System.Windows.Media.Brushes.Gray;
        public System.Windows.Media.Brush ColorStatus
        {
            get => _colorStatus;
            set { _colorStatus = value; OnPropertyChanged(); }
        }

        private int _conexoes;
        public int Conexoes
        {
            get => _conexoes;
            set { _conexoes = value; OnPropertyChanged(); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
