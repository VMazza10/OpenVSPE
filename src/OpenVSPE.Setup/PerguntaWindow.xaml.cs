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
            lblNota.Text = nota;
            if (string.IsNullOrEmpty(nota)) lblNota.Visibility = Visibility.Collapsed;
            btnSim.Content = textoSim;
            btnNao.Content = textoNao;
        }

        public static bool Perguntar(Window? dono, string titulo, string pergunta, IEnumerable<string> itens, string texto,
            string nota = "", string textoSim = "Sim", string textoNao = "Não")
        {
            var janela = new PerguntaWindow(titulo, pergunta, itens, texto, nota, textoSim, textoNao);
            if (dono != null && dono.IsVisible) janela.Owner = dono;
            else janela.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return janela.ShowDialog() == true;
        }

        private void btnSim_Click(object sender, RoutedEventArgs e) => DialogResult = true;
        private void btnNao_Click(object sender, RoutedEventArgs e) => DialogResult = false;

        private void Titulo_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }
    }
}
