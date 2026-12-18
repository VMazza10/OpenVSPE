using System.Windows.Media;

namespace OpenVSPE.UI
{
    /// <summary>Barra de baixo da tela: estado do serviço, IP e assinatura.</summary>
    public partial class BarraStatus : System.Windows.Controls.UserControl
    {
        public BarraStatus()
        {
            InitializeComponent();
        }

        /// <summary>true = ativo, false = inativo, null = erro ao verificar.</summary>
        public void MostrarServico(bool? ativo)
        {
            var (texto, ponto, fundo, borda, letra) = ativo switch
            {
                true => ("Serviço ativo", "#2EB82E", "#E6F6E6", "#B7E1B7", "#1E7B1E"),
                false => ("Serviço inativo", "#E5533D", "#FDECEA", "#F2B8AF", "#B03A28"),
                null => ("Erro ao verificar serviço", "#9E9E9E", "#EEEEEE", "#D0D0D0", "#555555"),
            };
            txtStatus.Text = texto;
            statusDot.Fill = Cor(ponto);
            pilulaStatus.Background = Cor(fundo);
            pilulaStatus.BorderBrush = Cor(borda);
            txtStatus.Foreground = Cor(letra);
        }

        public void MostrarIp(string ip) => txtIpLocal.Text = ip;

        /// <summary>IP mostrado na barra agora (ex.: "192.168.3.100").</summary>
        public string Ip => txtIpLocal.Text;

        /// <summary>Disparado quando o usuário clica no IP.</summary>
        public event EventHandler? IpClicado;

        private void Ip_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) => IpClicado?.Invoke(this, EventArgs.Empty);

        private static SolidColorBrush Cor(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
    }
}
