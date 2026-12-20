using System.Windows;

namespace OpenVSPE.Setup
{
    public partial class App : Application
    {
        // "--silencioso [--log arquivo]": usado pela atualização automática da 2.0.33 (tarefa \OpenVSPE\Atualizar, como SYSTEM).
        // Instala sem mostrar janela nem perguntar nada e devolve 0 (ok) ou 1 (falhou).
        private void App_Startup(object sender, StartupEventArgs e)
        {
            var args = e.Args;
            if (args.Any(a => a.Equals("--silencioso", StringComparison.OrdinalIgnoreCase)))
            {
                int i = Array.FindIndex(args, a => a.Equals("--log", StringComparison.OrdinalIgnoreCase));
                string? log = i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                int codigo = new MainWindow().InstalarSilencioso(log);
                Shutdown(codigo);
                return;
            }

            new MainWindow().Show();
        }
    }
}
