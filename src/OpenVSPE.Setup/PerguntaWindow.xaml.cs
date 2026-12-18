using System.Windows;
using System.Windows.Input;

namespace OpenVSPE.Setup
{
    // Pergunta Sim/Não com o visual do instalador.
    public partial class PerguntaWindow : Window
    {
        public PerguntaWindow(string titulo, string pergunta, IEnumerable<string> itens, string texto, string nota,
            string textoSim = "Sim", string textoNao = "Não")
        {
            InitializeComponent();
            Title = titulo;
            lblTitulo.Text = titulo;
            lblPergunta.Text = pergunta;
            var lista = itens.ToList();
            listaItens.ItemsSource = lista;
            if (lista.Count == 0) bordaItens.Visibility = Visibility.Collapsed;
            lblTexto.Text = texto;
            if (string.IsNullOrEmpty(texto)) lblTexto.Visibility = Visibility.Collapsed;
            lblNota.Text = nota;
            if (string.IsNullOrEmpty(nota)) lblNota.Visibility = Visibility.Collapsed;
            btnSim.Content = textoSim;
            btnNao.Content = textoNao;
        }

        public static bool Perguntar(Window? dono, string titulo, string pergunta, IEnumerable<string> itens, string texto,
            string nota = "", string textoSim = "Sim", string textoNao = "Não", bool padraoNao = false)
        {
            var janela = new PerguntaWindow(titulo, pergunta, itens, texto, nota, textoSim, textoNao);
            // Quando o Sim apaga algo, Enter fica no Não.
            if (padraoNao) { janela.btnSim.IsDefault = false; janela.btnNao.IsDefault = true; }
            if (dono != null && dono.IsVisible) janela.Owner = dono;
            else janela.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return janela.ShowDialog() == true;
        }

        // Aviso de um botão só (OK), no mesmo visual. Usado nos erros de instalar/desinstalar.
        public static void Avisar(Window? dono, string titulo, string mensagem, string texto, string nota = "")
        {
            var janela = new PerguntaWindow(titulo, mensagem, Array.Empty<string>(), texto, nota, textoSim: "OK");
            janela.btnNao.Visibility = Visibility.Collapsed;
            janela.btnSim.Width = 120;
            janela.btnSim.IsCancel = true;
            if (dono != null && dono.IsVisible) janela.Owner = dono;
            else janela.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            janela.ShowDialog();
        }

        private void btnSim_Click(object sender, RoutedEventArgs e) => DialogResult = true;
        private void btnNao_Click(object sender, RoutedEventArgs e) => DialogResult = false;

        private void Titulo_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }
    }
}
