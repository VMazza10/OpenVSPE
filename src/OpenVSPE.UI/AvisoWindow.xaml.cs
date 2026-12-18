using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Color = System.Windows.Media.Color;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;
using BrushConverter = System.Windows.Media.BrushConverter;
using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;

namespace OpenVSPE.UI
{
    public enum TipoAviso { Sucesso, Atencao, Erro, Remover, Info }

    // Aviso com o visual do instalador. Um botão (Testar, canal salvo) ou dois (confirmar Remover).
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

            // Segoe MDL2: E73E = check, E7BA = aviso, E711 = X, E74D = lixeira, E946 = info
            (string icone, string cor) = tipo switch
            {
                TipoAviso.Sucesso => ("\uE73E", "#3DDC84"),
                TipoAviso.Atencao => ("\uE7BA", "#FFC857"),
                TipoAviso.Remover => ("\uE74D", "#FF7070"),
                TipoAviso.Info => ("\uE946", "#00CFD5"),
                _ => ("\uE711", "#FF7070"),
            };
            var pincel = (SolidColorBrush)new BrushConverter().ConvertFromString(cor)!;
            icoTitulo.Text = icone;
            icoResultado.Text = icone;
            icoResultado.Foreground = pincel;
            circuloIcone.Background = new SolidColorBrush(Color.FromArgb(0x26, pincel.Color.R, pincel.Color.G, pincel.Color.B));
        }

        // Mostra a linha "IP x copiado." abaixo do nome do canal.
        public void MostrarIpCopiado(string? ip)
        {
            if (string.IsNullOrEmpty(ip)) return;
            runIp.Text = ip;
            painelIp.Visibility = Visibility.Visible;
        }

        // Vira pergunta de dois botões. Enter e Esc cancelam, para ninguém confirmar sem querer.
        // Se for para apagar algo, o botão de confirmar fica vermelho.
        public void ComoConfirmacao(string textoConfirmar, bool perigo)
        {
            btnOk.Content = textoConfirmar;
            if (perigo) btnOk.Style = (Style)FindResource("BotaoPerigo");
            btnOk.IsDefault = false;
            btnOk.IsCancel = false;
            btnCancelar.Visibility = Visibility.Visible;
            btnCancelar.IsDefault = true;
            btnCancelar.IsCancel = true;
        }

        public static void Mostrar(Window? dono, TipoAviso tipo, string titulo, string mensagem,
            IEnumerable<string>? itens = null, string texto = "", string nota = "", string? ipCopiado = null)
        {
            var janela = new AvisoWindow(tipo, titulo, mensagem, itens, texto, nota);
            janela.MostrarIpCopiado(ipCopiado);
            Abrir(janela, dono);
        }

        // Pergunta de confirmação no visual dos avisos. Devolve true só se clicar no botão de confirmar.
        public static bool Confirmar(Window? dono, string titulo, string mensagem, IEnumerable<string>? itens,
            string texto, string textoConfirmar, TipoAviso tipo = TipoAviso.Remover)
        {
            var janela = new AvisoWindow(tipo, titulo, mensagem, itens, texto, "");
            janela.ComoConfirmacao(textoConfirmar, perigo: tipo == TipoAviso.Remover);
            return Abrir(janela, dono) == true;
        }

        private static bool? Abrir(AvisoWindow janela, Window? dono)
        {
            if (dono != null && dono.IsVisible) janela.Owner = dono;
            else janela.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            return janela.ShowDialog();
        }

        private void btnOk_Click(object sender, RoutedEventArgs e) => DialogResult = true;

        private void btnCancelar_Click(object sender, RoutedEventArgs e) => DialogResult = false;

        private void Titulo_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }
    }
}
