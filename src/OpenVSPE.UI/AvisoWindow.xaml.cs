using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Color = System.Windows.Media.Color;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;
using BrushConverter = System.Windows.Media.BrushConverter;
using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;

namespace OpenVSPE.UI
{
    public enum TipoAviso { Sucesso, Atencao, Erro }

    // Aviso de um botão só, com o visual do instalador. Usado pelo botão Testar.
    public partial class AvisoWindow : Window
    {
        public AvisoWindow(TipoAviso tipo, string titulo, string mensagem, IEnumerable<string>? itens, string texto, string nota)
        {
            InitializeComponent();
            Title = titulo;
            lblTitulo.Text = titulo;
            lblMensagem.Text = mensagem;

            var lista = itens?.ToList() ?? new List<string>();
            listaItens.ItemsSource = lista;
            if (lista.Count == 0) bordaItens.Visibility = Visibility.Collapsed;

            lblTexto.Text = texto;
            if (string.IsNullOrEmpty(texto)) lblTexto.Visibility = Visibility.Collapsed;
            lblNota.Text = nota;
            if (string.IsNullOrEmpty(nota)) lblNota.Visibility = Visibility.Collapsed;

            // Segoe MDL2: E73E = check, E7BA = aviso, E711 = X
            (string icone, string cor) = tipo switch
            {
                TipoAviso.Sucesso => ("\uE73E", "#3DDC84"),
                TipoAviso.Atencao => ("\uE7BA", "#FFC857"),
                _ => ("\uE711", "#FF7070"),
            };
            var pincel = (SolidColorBrush)new BrushConverter().ConvertFromString(cor)!;
            icoTitulo.Text = icone;
            icoResultado.Text = icone;
            icoResultado.Foreground = pincel;
            circuloIcone.Background = new SolidColorBrush(Color.FromArgb(0x26, pincel.Color.R, pincel.Color.G, pincel.Color.B));
        }

        public static void Mostrar(Window? dono, TipoAviso tipo, string titulo, string mensagem,
            IEnumerable<string>? itens = null, string texto = "", string nota = "")
        {
            var janela = new AvisoWindow(tipo, titulo, mensagem, itens, texto, nota);
            if (dono != null && dono.IsVisible) janela.Owner = dono;
            else janela.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            janela.ShowDialog();
        }

        private void btnOk_Click(object sender, RoutedEventArgs e) => Close();

        private void Titulo_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }
    }
}
