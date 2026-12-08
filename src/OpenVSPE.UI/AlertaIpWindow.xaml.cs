using System.ComponentModel;
using System.Media;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace OpenVSPE.UI
{
    /// <summary>
    /// Alerta em tela cheia, piscando e sempre na frente, avisando que o IP do computador mudou.
    /// Só fecha pelos botões; Alt+F4 não fecha.
    /// </summary>
    public partial class AlertaIpWindow : Window
    {
        private static readonly System.Windows.Media.Brush CorEscura = Congelar(new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xB0, 0x00, 0x20)));
        private static readonly System.Windows.Media.Brush CorClara = Congelar(new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFF, 0x17, 0x44)));

        private readonly DispatcherTimer _piscar;
        private readonly Func<bool> _confirmarTecnico;
        private int _batidas;
        private bool _podeFechar;

        /// <param name="confirmarTecnico">Pede a senha do técnico (se houver) e devolve se pode aceitar o IP novo.</param>
        public AlertaIpWindow(string ipAnterior, string ipNovo, Func<bool> confirmarTecnico)
        {
            InitializeComponent();
            _confirmarTecnico = confirmarTecnico;
            AtualizarIps(ipAnterior, ipNovo);
            txtComputador.Text = $"Computador: {Environment.MachineName}";

            _piscar = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _piscar.Tick += (s, e) => Piscar();
            Loaded += (s, e) =>
            {
                _piscar.Start();
                SystemSounds.Hand.Play();
            };
        }

        /// <summary>O que a pessoa escolheu ao fechar o alerta.</summary>
        public RespostaAlertaIp Resposta { get; private set; } = RespostaAlertaIp.Nenhuma;

        public void AtualizarIps(string ipAnterior, string ipNovo)
        {
            txtIps.Text = $"Antes: {ipAnterior}     Agora: {ipNovo}";
        }

        /// <summary>Fecha o alerta sem resposta, por exemplo quando o IP antigo voltou.</summary>
        public void FecharSozinho()
        {
            _podeFechar = true;
            Close();
        }

        private void Piscar()
        {
            _batidas++;
            Background = _batidas % 2 == 0 ? CorEscura : CorClara;

            // A cada 3 segundos: bipa e volta para a frente de tudo, caso outro programa tenha coberto o alerta.
            if (_batidas % 6 == 0)
            {
                SystemSounds.Exclamation.Play();
                Topmost = false;
                Topmost = true;
            }
        }

        private void btnCiente_Click(object sender, RoutedEventArgs e)
        {
            Resposta = RespostaAlertaIp.Adiar;
            FecharSozinho();
        }

        private void btnAceitar_Click(object sender, RoutedEventArgs e)
        {
            // Deixa a janela da senha aparecer na frente do alerta.
            _piscar.Stop();
            Topmost = false;
            bool aceito;
            try
            {
                aceito = _confirmarTecnico();
            }
            finally
            {
                Topmost = true;
                _piscar.Start();
            }

            if (!aceito)
                return;

            Resposta = RespostaAlertaIp.AceitarIpNovo;
            FecharSozinho();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!_podeFechar)
            {
                e.Cancel = true;
                return;
            }

            _piscar.Stop();
            base.OnClosing(e);
        }

        private static System.Windows.Media.Brush Congelar(SolidColorBrush cor)
        {
            cor.Freeze();
            return cor;
        }
    }

    public enum RespostaAlertaIp
    {
        Nenhuma,
        Adiar,
        AceitarIpNovo
    }
}
