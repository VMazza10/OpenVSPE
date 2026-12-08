using System.Windows;

namespace OpenVSPE.UI
{
    /// <summary>
    /// Aviso simples, sempre na frente, de que o IP do computador mudou.
    /// Fica aberto até alguém fechar.
    /// </summary>
    public partial class AlertaIpWindow : Window
    {
        public AlertaIpWindow(string ipAnterior, string ipNovo)
        {
            InitializeComponent();
            AtualizarIps(ipAnterior, ipNovo);
        }

        public void AtualizarIps(string ipAnterior, string ipNovo)
        {
            txtIps.Text = $"Antes: {ipAnterior}    Agora: {ipNovo}";
        }

        private void btnFechar_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
