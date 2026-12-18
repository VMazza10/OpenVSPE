using System.Runtime.InteropServices;

namespace OpenVSPE.UI
{
    /// <summary>
    /// Tira da bandeja os ícones "fantasmas" de cópias do OpenVSPE que foram encerradas à força
    /// (instalador, Reabrir_OpenVSPE.bat, travamento). O Windows só apaga esses ícones quando o
    /// mouse passa por cima; aqui o próprio programa "passa o mouse" sobre a área dos ícones.
    /// Funciona na bandeja clássica (Windows 10). Na bandeja nova do Windows 11 as janelas não
    /// existem e nada acontece.
    /// </summary>
    internal static class LimpezaBandeja
    {
        private const uint WM_MOUSEMOVE = 0x0200;
        private const uint SMTO_ABORTIFHUNG = 0x0002;
        private const int Passo = 4;

        public static void TirarIconesMortos()
        {
            try
            {
                var barra = FindWindow("Shell_TrayWnd", null);
                var areaNotificacao = Filha(barra, "TrayNotifyWnd");
                var pager = Filha(areaNotificacao, "SysPager");
                PassarMouse(Filha(pager, "ToolbarWindow32"));
                PassarMouse(Filha(areaNotificacao, "ToolbarWindow32"));

                // Ícones escondidos (setinha "^" ao lado do relógio).
                var escondidos = FindWindow("NotifyIconOverflowWindow", null);
                PassarMouse(Filha(escondidos, "ToolbarWindow32"));
            }
            catch
            {
                // Só limpeza visual: nunca atrapalha a abertura do programa.
            }
        }

        // Sem a janela mãe, FindWindowEx procuraria em todas as janelas abertas: aí devolve nada.
        private static IntPtr Filha(IntPtr mae, string classe) =>
            mae == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(mae, IntPtr.Zero, classe, null);

        private static void PassarMouse(IntPtr barraIcones)
        {
            if (barraIcones == IntPtr.Zero || !GetClientRect(barraIcones, out var area))
                return;

            for (int x = 0; x < area.Right; x += Passo)
            {
                for (int y = 0; y < area.Bottom; y += Passo)
                {
                    var posicao = (IntPtr)((y << 16) | (x & 0xFFFF));
                    // Timeout curto: se o Explorer estiver travado, desiste em vez de travar a tela.
                    if (SendMessageTimeout(barraIcones, WM_MOUSEMOVE, IntPtr.Zero, posicao,
                            SMTO_ABORTIFHUNG, 100, out _) == IntPtr.Zero)
                        return;
                }
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam,
            uint fuFlags, uint uTimeout, out IntPtr lpdwResult);
    }
}
