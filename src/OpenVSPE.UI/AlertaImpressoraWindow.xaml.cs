using System.Windows;
using OpenVSPE.Core.Impressora;

namespace OpenVSPE.UI
{
    /// <summary>
    /// Aviso simples, sempre na frente, de que a impressora está com problema.
    /// Fecha sozinho quando o problema some; se alguém fechar, só volta se o problema mudar.
    /// </summary>
    public partial class AlertaImpressoraWindow : Window
    {
        public AlertaImpressoraWindow()
        {
            InitializeComponent();
        }

        public string Canal { get; private set; } = string.Empty;
        public ProblemaImpressora Problema { get; private set; }

        public void Mostrar(string canal, ProblemaImpressora problema, string nomeImpressora)
        {
            Canal = canal;
            Problema = problema;
            txtTitulo.Text = AvisoImpressora.Titulo(problema);
            txtDetalhe.Text = AvisoImpressora.Detalhe(problema);
            txtImpressora.Text = string.IsNullOrWhiteSpace(nomeImpressora) ? string.Empty : $"Impressora: {nomeImpressora}";
        }

        private void btnFechar_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
