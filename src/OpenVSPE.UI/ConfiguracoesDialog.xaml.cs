using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using OpenVSPE.Core;
using OpenVSPE.Core.Configuration;
using OpenVSPE.Core.Models;
using OpenVSPE.UI.Services;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;

namespace OpenVSPE.UI
{
    public partial class ConfiguracoesDialog : Window
    {
        private const string FiltroJson = "Arquivos JSON (*.json)|*.json";
        private const string FiltroImportar = "Canais do OpenVSPE ou do VSPE antigo (*.json;*.vspe)|*.json;*.vspe|Arquivos JSON (*.json)|*.json|VSPE antigo (*.vspe)|*.vspe";
        private readonly AppConfig _config;
        private readonly ConfigManager _configManager;
        private readonly string? _atalhoInicializar;
        private bool _reiniciandoMotor;

        public ConfiguracoesDialog(AppConfig config, ConfigManager configManager)
        {
            InitializeComponent();
            _config = config;
            _configManager = configManager;

            var pastaInicializar = Environment.GetFolderPath(
                Environment.SpecialFolder.Startup, Environment.SpecialFolderOption.DoNotVerify);
            if (!string.IsNullOrEmpty(pastaInicializar))
                _atalhoInicializar = Path.Combine(pastaInicializar, "OpenVSPE.lnk");

            chkAbrirComWindows.IsChecked = File.Exists(_atalhoInicializar);
            chkReabrirSozinho.IsChecked = _config.ReabrirSozinho;
            chkAlertarMudancaIp.IsChecked = _config.AlertarMudancaIp;
            chkAlertarImpressora.IsChecked = _config.AlertarImpressora;
            chkDestravarFila.IsChecked = _config.DestravarFilaSozinho;
            txtIpConhecido.Text = string.IsNullOrEmpty(_config.IpConhecido)
                ? "Chame o suporte se o alerta aparecer."
                : $"IP registrado deste computador: {_config.IpConhecido}";
            chkRemoverSenha.IsEnabled = SenhaTecnico.TemSenha(_config.SenhaTecnico);
        }

        public bool CanaisImportados { get; private set; }

        private void btnSalvar_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var senha = _config.SenhaTecnico;
                var novaSenha = txtNovaSenha.Password;
                if (chkRemoverSenha.IsChecked == true)
                    senha = null;
                else if (novaSenha.Length > 0)
                    senha = SenhaTecnico.Gerar(novaSenha);

                SalvarOpcoes(chkAbrirComWindows.IsChecked == true, chkReabrirSozinho.IsChecked == true,
                    chkAlertarMudancaIp.IsChecked == true, chkAlertarImpressora.IsChecked == true,
                    chkDestravarFila.IsChecked == true, senha);
                DialogResult = true;
            }
            catch (Exception ex)
            {
                MostrarErro($"Não foi possível salvar as configurações.\n\n{ex.Message}");
            }
        }

        private void SalvarOpcoes(bool abrirComWindows, bool reabrirSozinho, bool alertarMudancaIp,
            bool alertarImpressora, bool destravarFila, string? senha)
        {
            var caminhoAtalho = _atalhoInicializar
                ?? throw new IOException("A pasta Inicializar do Windows não foi encontrada.");
            var atalhoAnterior = File.Exists(caminhoAtalho) ? File.ReadAllBytes(caminhoAtalho) : null;
            var reabrirAnterior = _config.ReabrirSozinho;
            var alertarIpAnterior = _config.AlertarMudancaIp;
            var alertarImpressoraAnterior = _config.AlertarImpressora;
            var destravarFilaAnterior = _config.DestravarFilaSozinho;
            var senhaAnterior = _config.SenhaTecnico;

            try
            {
                AtualizarAtalho(caminhoAtalho, abrirComWindows);
                _config.ReabrirSozinho = reabrirSozinho;
                _config.AlertarMudancaIp = alertarMudancaIp;
                _config.AlertarImpressora = alertarImpressora;
                _config.DestravarFilaSozinho = destravarFila;
                _config.SenhaTecnico = senha;
                _configManager.Salvar(_config);
            }
            catch (Exception ex)
            {
                _config.ReabrirSozinho = reabrirAnterior;
                _config.AlertarMudancaIp = alertarIpAnterior;
                _config.AlertarImpressora = alertarImpressoraAnterior;
                _config.DestravarFilaSozinho = destravarFilaAnterior;
                _config.SenhaTecnico = senhaAnterior;
                try
                {
                    if (atalhoAnterior is null)
                        File.Delete(caminhoAtalho);
                    else
                        File.WriteAllBytes(caminhoAtalho, atalhoAnterior);
                }
                catch (Exception erroAtalho)
                {
                    throw new IOException(
                        $"{ex.Message}\nNão foi possível restaurar o atalho de Inicializar. {erroAtalho.Message}", ex);
                }

                throw;
            }
        }

        private static void AtualizarAtalho(string caminhoAtalho, bool abrirComWindows)
        {
            if (!abrirComWindows)
            {
                if (File.Exists(caminhoAtalho))
                    File.Delete(caminhoAtalho);
                return;
            }

            var executavel = Environment.ProcessPath
                ?? throw new IOException("Não foi possível localizar o executável do OpenVSPE.");
            var pastaExecutavel = Path.GetDirectoryName(executavel)!;
            Directory.CreateDirectory(Path.GetDirectoryName(caminhoAtalho)!);

            var tipoShell = Type.GetTypeFromProgID("WScript.Shell")
                ?? throw new InvalidOperationException("O componente WScript.Shell não está disponível.");
            var shell = Activator.CreateInstance(tipoShell)
                ?? throw new InvalidOperationException("Não foi possível abrir o componente WScript.Shell.");
            dynamic? atalho = null;
            try
            {
                atalho = ((dynamic)shell).CreateShortcut(caminhoAtalho);
                atalho!.TargetPath = executavel;
                atalho.WorkingDirectory = pastaExecutavel;
                atalho.IconLocation = Path.Combine(pastaExecutavel, "app.ico") + ",0";
                atalho.Save();
            }
            finally
            {
                if (atalho is not null)
                    Marshal.ReleaseComObject((object)atalho);
                Marshal.ReleaseComObject(shell);
            }
        }

        private async void btnReiniciarMotor_Click(object sender, RoutedEventArgs e)
        {
            _reiniciandoMotor = true;
            conteudo.IsEnabled = false;
            btnReiniciarMotor.Content = "Reiniciando…";
            try
            {
                // O motor travado em uma porta USB/COM pode demorar a fechar: não desiste aqui.
                bool antigoFechou = await EncerrarMotoresAsync(TimeSpan.FromSeconds(15));

                // O motor novo espera o antigo soltar a vaga (mutex) em vez de fechar na hora.
                if (!Vigia.AbrirMotor(AppDomain.CurrentDomain.BaseDirectory, reinicio: true))
                    throw new InvalidOperationException("Não foi possível abrir o motor do OpenVSPE.");

                if (await EsperarMotorResponderAsync(TimeSpan.FromSeconds(Vigia.EsperaReinicioMotorSegundos + 10)))
                {
                    AvisoWindow.Mostrar(this, TipoAviso.Sucesso, "Configurações", "Motor reiniciado.");
                }
                else if (!antigoFechou)
                {
                    MostrarErro("O motor antigo não fechou.",
                        "Tire o cabo USB da impressora, espere 5 segundos, coloque de novo " +
                        "e clique em Reiniciar motor. Se não resolver, chame o suporte.");
                }
                else
                {
                    MostrarErro("O motor não respondeu depois de reiniciar.", "Chame o suporte.");
                }
            }
            catch (Exception ex)
            {
                MostrarErro("Não foi possível reiniciar o motor.", ex.Message);
            }
            finally
            {
                _reiniciandoMotor = false;
                btnReiniciarMotor.Content = "Reiniciar motor";
                conteudo.IsEnabled = true;
            }
        }

        /// <summary>Encerra os motores abertos. Retorna false se algum não fechou dentro do prazo.</summary>
        private static async Task<bool> EncerrarMotoresAsync(TimeSpan prazoFechar)
        {
            var motores = Process.GetProcessesByName(Vigia.ProcessoMotor);
            try
            {
                foreach (var motor in motores)
                {
                    try
                    {
                        motor.Kill();
                    }
                    catch (Exception) when (motor.HasExited)
                    {
                        // O motor já encerrou.
                    }
                }

                using var prazo = new CancellationTokenSource(prazoFechar);
                try
                {
                    await Task.WhenAll(motores.Select(motor => motor.WaitForExitAsync(prazo.Token)));
                    return true;
                }
                catch (OperationCanceledException)
                {
                    return false;
                }
            }
            finally
            {
                foreach (var motor in motores)
                    motor.Dispose();
            }
        }

        /// <summary>Espera o motor responder pelo canal de controle (o mesmo da pílula "Serviço ativo").</summary>
        private static async Task<bool> EsperarMotorResponderAsync(TimeSpan prazo)
        {
            var relogio = Stopwatch.StartNew();
            while (relogio.Elapsed < prazo)
            {
                if (await PipeClient.ServicoDisponivelAsync())
                    return true;
                await Task.Delay(500);
            }
            return false;
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (_reiniciandoMotor)
                e.Cancel = true;
        }

        private void btnExportarCanais_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var data = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var arquivo = new SaveFileDialog
                {
                    Filter = FiltroJson,
                    DefaultExt = ".json",
                    FileName = $"OpenVSPE-canais-{Environment.MachineName}-{data}.json"
                };
                if (arquivo.ShowDialog(this) == true)
                    File.WriteAllText(arquivo.FileName, ConfigManager.ExportarCanais(_config));
            }
            catch (Exception ex)
            {
                MostrarErro("Não foi possível exportar os canais.", ex.Message);
            }
        }

        private void btnImportarCanais_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var arquivo = new OpenFileDialog { Filter = FiltroImportar };
                if (arquivo.ShowDialog(this) != true)
                    return;

                var canais = ConfigManager.LerCanaisDoArquivo(arquivo.FileName);
                var canaisAnteriores = _config.Canais;
                if (!AvisoWindow.Confirmar(this, "Importar canais",
                        $"Trocar os {canaisAnteriores.Count} canais atuais pelos {canais.Count} do arquivo?",
                        null, "Os canais atuais serão substituídos.", "Importar", TipoAviso.Atencao))
                    return;

                _config.Canais = canais;
                try
                {
                    _configManager.Salvar(_config);
                }
                catch
                {
                    _config.Canais = canaisAnteriores;
                    throw;
                }

                CanaisImportados = true;
            }
            catch (InvalidDataException ex)
            {
                MostrarErro(ex.Message);
            }
            catch (Exception ex)
            {
                MostrarErro("Não foi possível importar os canais.", ex.Message);
            }
        }

        private void MostrarErro(string mensagem, string detalhe = "")
        {
            AvisoWindow.Mostrar(this, TipoAviso.Erro, "Configurações", mensagem, nota: detalhe);
        }
    }
}
