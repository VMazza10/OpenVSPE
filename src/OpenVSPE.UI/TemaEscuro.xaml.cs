using System.Windows;
using System.Windows.Input;
using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;

namespace OpenVSPE.UI
{
    // Código da moldura das janelas escuras: arrastar pela faixa do título e fechar no X.
    public partial class TemaEscuro : ResourceDictionary
    {
        public TemaEscuro()
        {
            InitializeComponent();
        }

        private void Titulo_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && sender is DependencyObject origem)
                Window.GetWindow(origem)?.DragMove();
        }

        private void Fechar_Click(object sender, RoutedEventArgs e)
        {
            if (sender is DependencyObject origem)
                Window.GetWindow(origem)?.Close();
        }
    }
}
