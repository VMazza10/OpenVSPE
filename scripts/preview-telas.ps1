# Desenha as telas de aviso em PNG, sem abrir nada na tela, para conferir o visual no CI.
# Uso: pwsh -File scripts/preview-telas.ps1 -Ui <pasta do exe da UI> -Saida <pasta>
param([string]$Ui, [string]$Saida)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
New-Item -ItemType Directory -Force $Saida | Out-Null
$exe = Get-ChildItem $Ui -Filter 'OpenVSPE_V*.dll' | Select-Object -First 1
if (-not $exe) { $exe = Get-ChildItem $Ui -Filter 'OpenVSPE_V*.exe' | Select-Object -First 1 }
$asm = [System.Reflection.Assembly]::LoadFrom($exe.FullName)
$tipoJanela = $asm.GetType('OpenVSPE.UI.AvisoWindow')
$tipoAviso = $asm.GetType('OpenVSPE.UI.TipoAviso')

function Salvar([System.Windows.FrameworkElement]$el, [string]$nome, [double]$largura) {
    $el.Measure([System.Windows.Size]::new($largura, [double]::PositiveInfinity))
    $el.Arrange([System.Windows.Rect]::new(0, 0, $largura, $el.DesiredSize.Height))
    $el.UpdateLayout()
    $bmp = [System.Windows.Media.Imaging.RenderTargetBitmap]::new([int]($largura * 2), [int]($el.ActualHeight * 2), 192, 192, [System.Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($el)
    $png = [System.Windows.Media.Imaging.PngBitmapEncoder]::new()
    $png.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $f = [System.IO.File]::Create((Join-Path $Saida "$nome.png")); $png.Save($f); $f.Close()
    Write-Host "OK $nome"
    # Também no log, em base64, para quem não consegue baixar o artefato
    $b64 = [Convert]::ToBase64String([System.IO.File]::ReadAllBytes((Join-Path $Saida "$nome.png")))
    for ($k = 0; $k -lt $b64.Length; $k += 4000) { Write-Host "PNG64 $nome $($b64.Substring($k, [Math]::Min(4000, $b64.Length - $k)))" }
}

function Aviso($nome, $tipo, $titulo, $msg, [string[]]$itens, $texto, $nota, $ip = $null, $confirmar = $null) {
    $w = [Activator]::CreateInstance($tipoJanela, @([Enum]::Parse($tipoAviso, $tipo), $titulo, $msg, $itens, $texto, $nota))
    if ($ip) { $w.MostrarIpCopiado($ip) }
    if ($confirmar) { $w.ComoConfirmacao($confirmar, $tipo -eq 'Remover') }
    $c = $w.Content; $w.Content = $null
    $fundo = [System.Windows.Controls.Border]::new(); $fundo.Background = [System.Windows.Media.Brushes]::White; $fundo.Child = $c
    Salvar $fundo $nome 480
}

Aviso 'serial-sem-resposta' 'Atencao' 'Teste do canal serial' 'O aparelho na COM1 do canal TCP COM1 : 9100 não respondeu em 3 segundos.' @() 'Confira o cabo, a porta COM1 e a velocidade (9600) do canal.' ''
Aviso 'balanca-ok' 'Sucesso' 'Teste da balança' 'Peso lido da balança TCP COM1 : 8899:' @('00150') '' ''
Aviso 'balanca-sem-peso' 'Atencao' 'Teste da balança' 'Balança sem peso.' @() 'Coloque um produto no prato e clique em Testar de novo.' 'Leitura: NNNNN'
Aviso 'canal-parado' 'Erro' 'Teste da balança' 'Não consegui ligar no canal TCP COM1 : 8899 (porta TCP 8899).' @() 'Veja se o canal está iniciado, com o ícone verde.' 'Nenhuma conexão pôde ser feita porque a máquina de destino as recusou ativamente.'
Aviso 'impressora-ok' 'Sucesso' 'Teste de impressão' 'Teste enviado para a impressora:' @('EPSON TM-T20') 'Verifique se o papel saiu impresso.' ''
Aviso 'canal-cadastrado' 'Sucesso' 'Canal cadastrado' 'Canal cadastrado com sucesso:' @('TCP USB : 9100') '' ''
Aviso 'canal-alterado' 'Sucesso' 'Canal alterado' 'Alterações salvas com sucesso:' @('TCP COM1 : 8899') '' '' '192.168.3.100'
Aviso 'canal-cadastrado-ip' 'Sucesso' 'Canal cadastrado' 'Canal cadastrado com sucesso:' @('PRN SCREEN : 9100') '' '' '192.168.3.100'
Aviso 'remover-canal' 'Remover' 'Remover canal' 'Deseja remover este canal?' @('PRN SCREEN : 9100') 'Esta ação não pode ser desfeita.' '' $null 'Remover'
Aviso 'importar-canais' 'Atencao' 'Importar canais' 'Trocar os 2 canais atuais pelos 3 do arquivo?' @() 'Os canais atuais serão substituídos.' '' $null 'Importar'
Aviso 'reparo-confirmar' 'Atencao' 'Reparar balança' 'Fazer o reparo forçado na porta:' @('COM1') 'O dispositivo será removido do Windows e instalado de novo automaticamente.' '' $null 'Reparar'
Aviso 'motor-tempo' 'Erro' 'Configurações' 'O tempo para reiniciar o motor se esgotou.' @() '' ''
Aviso 'ja-aberto' 'Info' 'OpenVSPE' 'O OpenVSPE já está em execução.' @() '' ''
Aviso 'ip-invalido' 'Atencao' 'Canal' 'Interface IP inválida:' @('192.168.3') 'Use 0.0.0.0 para escutar em todas as interfaces (recomendado), 127.0.0.1/localhost para aceitar só conexões deste PC, ou um IP deste PC.' ''

# Ícone novo do botão Testar, como fica na barra
$p = [System.Windows.Controls.StackPanel]::new(); $p.Orientation = 'Horizontal'; $p.Background = [System.Windows.Media.Brushes]::WhiteSmoke
$i = [System.Windows.Controls.TextBlock]::new(); $i.Text = [string][char]0xE9D5; $i.FontFamily = 'Segoe MDL2 Assets'; $i.FontSize = 16; $i.Foreground = [System.Windows.Media.Brushes]::Teal; $i.Margin = '6,4,0,4'
$t = [System.Windows.Controls.TextBlock]::new(); $t.Text = '  Testar'; $t.VerticalAlignment = 'Center'
$p.Children.Add($i) | Out-Null; $p.Children.Add($t) | Out-Null
Salvar $p 'icone-testar' 90

# Barra de baixo da tela principal (serviço, IP e assinatura), na largura padrão da janela
$tipoBarra = $asm.GetType('OpenVSPE.UI.BarraStatus')
foreach ($estado in @(@('barra-ativo', $true), @('barra-inativo', $false))) {
    $b = [Activator]::CreateInstance($tipoBarra)
    $b.MostrarServico([Nullable[bool]]$estado[1])
    $b.MostrarIp('192.168.3.100')
    Salvar $b $estado[0] 800
}

# Janelas de formulário (tema escuro). Desenha só o conteúdo dentro da moldura do tema,
# sem abrir a janela: copia os recursos da janela para um ContentControl com o mesmo molde.
$core = [System.Reflection.Assembly]::LoadFrom((Join-Path (Resolve-Path $Ui) 'OpenVSPE.Core.dll'))
function Janela($nome, $w, [double]$largura) {
    $tema = $w.Resources.MergedDictionaries[0]
    $c = $w.Content; $w.Content = $null
    $cc = [System.Windows.Controls.ContentControl]::new()
    $cc.Resources = $w.Resources
    $cc.Template = $tema['MolduraJanela']
    $cc.Tag = $w.Title
    $cc.Foreground = $tema['CorTexto']
    $cc.FontFamily = 'Segoe UI'; $cc.FontSize = 13
    $cc.UseLayoutRounding = $true
    $cc.Content = $c
    $fundo = [System.Windows.Controls.Border]::new(); $fundo.Background = [System.Windows.Media.Brushes]::White; $fundo.Child = $cc
    Salvar $fundo $nome $largura
}
function Tentar($nome, [scriptblock]$bloco) {
    try { & $bloco } catch { Write-Host "FALHOU $nome $($_.Exception.ToString())" }
}

Tentar 'senha' { Janela 'form-senha' ([Activator]::CreateInstance($asm.GetType('OpenVSPE.UI.SenhaDialog'))) 384 }
Tentar 'canal-serial' {
    $w = [Activator]::CreateInstance($asm.GetType('OpenVSPE.UI.ChannelDialog'), @($null))
    Janela 'form-canal-serial' $w 584
}
Tentar 'canal-impressora' {
    $w = [Activator]::CreateInstance($asm.GetType('OpenVSPE.UI.ChannelDialog'), @($null))
    $w.FindName('rbPrinter').IsChecked = $true
    Janela 'form-canal-impressora' $w 584
}
Tentar 'serial' { Janela 'form-serial' ([Activator]::CreateInstance($asm.GetType('OpenVSPE.UI.SerialSettingsDialog'))) 444 }
Tentar 'configuracoes' {
    $cfg = [Activator]::CreateInstance($core.GetType('OpenVSPE.Core.Models.AppConfig'))
    $cfg.IpConhecido = '192.168.3.100'
    $pasta = Join-Path ([System.IO.Path]::GetTempPath()) 'openvspe-preview'
    $mgr = [Activator]::CreateInstance($core.GetType('OpenVSPE.Core.Configuration.ConfigManager'), [object[]]@([string]$pasta))
    $w = [Activator]::CreateInstance($asm.GetType('OpenVSPE.UI.ConfiguracoesDialog'), @($cfg, $mgr))
    $w.FindName('chkReabrirSozinho').IsChecked = $true
    $w.FindName('chkAlertarImpressora').IsChecked = $true
    Janela 'form-configuracoes' $w 544
}
Tentar 'alerta-ip' { Janela 'form-alerta-ip' ([Activator]::CreateInstance($asm.GetType('OpenVSPE.UI.AlertaIpWindow'), @('192.168.3.100', '192.168.3.150'))) 504 }
Tentar 'alerta-impressora' {
    $w = [Activator]::CreateInstance($asm.GetType('OpenVSPE.UI.AlertaImpressoraWindow'))
    $p = [Enum]::Parse($core.GetType('OpenVSPE.Core.Impressora.ProblemaImpressora'), 'SemPapel')
    $w.Mostrar('PRN EPSON : 9100', $p, 'EPSON TM-T20')
    Janela 'form-alerta-impressora' $w 504
}
Tentar 'alerta-usb' {
    $w = [Activator]::CreateInstance($asm.GetType('OpenVSPE.UI.AlertaImpressoraWindow'))
    $p = [Enum]::Parse($core.GetType('OpenVSPE.Core.Impressora.ProblemaImpressora'), 'ReconectarUsb')
    $w.Mostrar('PRN EPSON : 9100', $p, 'EPSON TM-T20X Receipt')
    Janela 'form-alerta-usb' $w 504
}
