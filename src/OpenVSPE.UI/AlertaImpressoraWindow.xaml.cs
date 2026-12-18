using System.Windows;
using System.Windows.Media;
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
            // "Aguarde" não é erro do operador: título em azul. Os outros avisos ficam em vermelho (tons claros, fundo escuro).
            txtTitulo.Foreground = new SolidColorBrush(problema == ProblemaImpressora.Destravando
                ? System.Windows.Media.Color.FromRgb(0x5A, 0xB0, 0xFF)
                : System.Windows.Media.Color.FromRgb(0xFF, 0x70, 0x70));
            txtDetalhe.Text = AvisoImpressora.Detalhe(problema);
            txtImpressora.Text = string.IsNullOrWhiteSpace(nomeImpressora) ? string.Empty : $"Impressora: {nomeImpressora}";
        }

        private void btnFechar_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
