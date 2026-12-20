# ===================================================================
# OpenVSPE - Atualização automática pelas Releases do GitHub.
# Roda como SYSTEM pela tarefa \OpenVSPE\Atualizar, quando o computador liga (boot ou logon).
#
# Para não travar o cliente no meio da operação, só instala logo depois de o
# Windows ligar (até -MinutosAposLigar minutos). Fora disso, só baixa e deixa
# pronta para instalar no próximo boot.
#
#  1. Se já existe uma versão baixada e conferida, instala na hora (sem esperar internet).
#  2. Procura a última Release; se for mais nova, baixa o .zip e confere o SHA-256.
#  3. Se ainda estiver no começo do boot, instala; senão fica para o próximo boot.
#  Antes de instalar guarda uma cópia da versão atual; se o instalador falhar, volta ela.
#
# Uso à mão (como administrador):
#   .\atualizar-openvspe.ps1 -Agora                 procura, baixa e instala já
#   .\atualizar-openvspe.ps1 -Pacote C:\x\OpenVSPE_V2.0.31.zip -Agora   instala de um zip local
#   .\atualizar-openvspe.ps1 -SoVerificar           só diz se tem versão nova
#   .\atualizar-openvspe.ps1 -SoBaixar              baixa e deixa pronta, sem instalar
# Log: %ProgramData%\OpenVSPE\atualizacao\atualizacao.log
# ===================================================================
param(
    [string]$PastaInstalacao = (Split-Path -Parent $PSScriptRoot),
    [int]$MinutosAposLigar = 10,
    [switch]$Agora,
    [switch]$SoVerificar,
    [switch]$SoBaixar,
    [string]$Pacote = '',
    [string]$VersaoInstalada = ''   # só para teste: finge que esta é a versão instalada
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # a barra de progresso deixa o download muito lento
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$Repositorio = 'VMazza10/OpenVSPE'
$PastaDados = Join-Path $env:ProgramData 'OpenVSPE\atualizacao'
$ArquivoLog = Join-Path $PastaDados 'atualizacao.log'
$PastaCopia = Join-Path $PastaDados 'copia-anterior'
$MaxTentativas = 3
New-Item -ItemType Directory -Path $PastaDados -Force | Out-Null

function Log([string]$texto) {
    $linha = "[{0:yyyy-MM-dd HH:mm:ss}] {1}" -f (Get-Date), $texto
    Write-Host $linha
    Add-Content -Path $ArquivoLog -Value $linha -Encoding UTF8
}

function Cortar-Log {
    # Guarda só as últimas 1000 linhas.
    try {
        $linhas = Get-Content -Path $ArquivoLog -Encoding UTF8 -ErrorAction Stop
        if ($linhas.Count -gt 1000) { $linhas | Select-Object -Last 1000 | Set-Content -Path $ArquivoLog -Encoding UTF8 }
    } catch { }
}

function Ler-Versao([string]$texto) {
    $achou = [regex]::Match($texto, '(\d+\.\d+\.\d+)')
    if ($achou.Success) { return [version]$achou.Groups[1].Value }
    return $null
}

function Versao-Instalada {
    if ($VersaoInstalada) { return [version]$VersaoInstalada }
    $pastaUi = Join-Path $PastaInstalacao 'ui'
    if (-not (Test-Path $pastaUi)) { return $null }
    $versoes = Get-ChildItem -Path $pastaUi -Filter 'OpenVSPE_V*.exe' -File | ForEach-Object { Ler-Versao $_.Name } | Where-Object { $_ }
    return $versoes | Sort-Object -Descending | Select-Object -First 1
}

# "Acabou de ligar" = Windows ligou há pouco OU o usuário acabou de entrar (explorer recém-aberto).
# Com a Inicialização rápida do Windows, desligar e ligar não reinicia o LastBootUpTime, só o logon.
function Logo-Apos-Ligar {
    if ($Agora) { return $true }
    $inicio = @((Get-CimInstance Win32_OperatingSystem).LastBootUpTime)
    $inicio += Get-CimInstance Win32_Process -Filter "Name='explorer.exe'" -ErrorAction SilentlyContinue | ForEach-Object { $_.CreationDate }
    $maisRecente = $inicio | Where-Object { $_ } | Sort-Object -Descending | Select-Object -First 1
    return ((Get-Date) - $maisRecente).TotalMinutes -le $MinutosAposLigar
}

# No boot a rede pode demorar a subir: tenta por até 3 minutos.
function Buscar-UltimaRelease {
    $cabecalho = @{ 'User-Agent' = 'OpenVSPE-Atualizador'; 'Accept' = 'application/vnd.github+json' }
    $prazo = (Get-Date).AddMinutes(3)
    while ($true) {
        try {
            return Invoke-RestMethod -Uri "https://api.github.com/repos/$Repositorio/releases/latest" -Headers $cabecalho -TimeoutSec 30 -UseBasicParsing
        } catch {
            if ((Get-Date) -gt $prazo) { throw "Sem acesso ao GitHub: $($_.Exception.Message)" }
            Start-Sleep -Seconds 20
        }
    }
}

# Uma pasta pronta = zip baixado, conferido e extraído, com o instalador, ui e service dentro.
function Pasta-Da-Versao([version]$v) { Join-Path $PastaDados "V$v" }

function Esta-Pronta([version]$v) {
    $pasta = Pasta-Da-Versao $v
    return (Test-Path (Join-Path $pasta 'pronta.txt')) `
        -and (Test-Path (Join-Path $pasta "OpenVSPE_V$v.exe")) `
        -and (Test-Path (Join-Path $pasta "ui\OpenVSPE_V$v.exe")) `
        -and (Test-Path (Join-Path $pasta 'service\OpenVSPE.Service.exe'))
}

function Versao-Pronta {
    $versoes = Get-ChildItem -Path $PastaDados -Directory -Filter 'V*' -ErrorAction SilentlyContinue |
        ForEach-Object { Ler-Versao $_.Name } | Where-Object { $_ -and (Esta-Pronta $_) }
    return $versoes | Sort-Object -Descending | Select-Object -First 1
}

function Extrair-Pacote([string]$zip, [version]$v) {
    $pasta = Pasta-Da-Versao $v
    if (Test-Path $pasta) { Remove-Item -Path $pasta -Recurse -Force }
    Expand-Archive -Path $zip -DestinationPath $pasta -Force
    # Release gerada com a pasta DEPLOY dentro do zip: usa o que estiver dentro dela.
    $deploy = Join-Path $pasta 'DEPLOY'
    if (-not (Test-Path (Join-Path $pasta 'ui')) -and (Test-Path (Join-Path $deploy 'ui'))) {
        Get-ChildItem -Path $deploy | Move-Item -Destination $pasta
        Remove-Item -Path $deploy -Recurse -Force
    }
    Set-Content -Path (Join-Path $pasta 'pronta.txt') -Value (Get-Date -Format s)
    if (-not (Esta-Pronta $v)) {
        Remove-Item -Path $pasta -Recurse -Force
        throw "O pacote da versão $v está incompleto (falta o instalador, ui ou service)."
    }
}

function Baixar-Versao($release, [version]$v) {
    $nome = "OpenVSPE_V$v.zip"
    $arquivo = $release.assets | Where-Object { $_.name -eq $nome } | Select-Object -First 1
    if (-not $arquivo) { throw "A Release v$v não tem o arquivo $nome." }

    $zip = Join-Path $PastaDados $nome
    $parcial = "$zip.baixando"
    Remove-Item -Path $zip, $parcial -Force -ErrorAction SilentlyContinue
    Log "Baixando $nome ($([math]::Round($arquivo.size / 1MB)) MB)..."
    Invoke-WebRequest -Uri $arquivo.browser_download_url -OutFile $parcial -UseBasicParsing -TimeoutSec 1800 -Headers @{ 'User-Agent' = 'OpenVSPE-Atualizador' }

    # Confere o arquivo: SHA-256 publicado pelo GitHub (ou pelo menos o tamanho).
    $tamanho = (Get-Item $parcial).Length
    if ($tamanho -ne [long]$arquivo.size) {
        Remove-Item $parcial -Force
        throw "Download incompleto ($tamanho de $($arquivo.size) bytes)."
    }
    if ($arquivo.digest -and $arquivo.digest -like 'sha256:*') {
        $esperado = $arquivo.digest.Substring(7)
        $obtido = (Get-FileHash -Path $parcial -Algorithm SHA256).Hash
        if ($obtido -ne $esperado) {
            Remove-Item $parcial -Force
            throw "O arquivo baixado não confere (SHA-256 diferente do publicado)."
        }
        Log 'SHA-256 conferido.'
    }
    Move-Item -Path $parcial -Destination $zip
    Extrair-Pacote $zip $v
    Remove-Item -Path $zip -Force
    Log "Versão $v baixada e pronta para instalar."
}

# Quantas vezes já tentou instalar esta versão (para não ficar tentando todo boot uma versão que falha).
function Tentativas([version]$v) {
    $arq = Join-Path (Pasta-Da-Versao $v) 'tentativas.txt'
    if (Test-Path $arq) { return [int](Get-Content $arq -TotalCount 1) }
    return 0
}

function Parar-OpenVSPE {
    Get-Process -Name 'OpenVSPE*' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 2
}

function Voltar-Copia {
    Log 'Voltando a versão anterior...'
    Parar-OpenVSPE
    foreach ($sub in 'ui', 'service') {
        $destino = Join-Path $PastaInstalacao $sub
        if (Test-Path $destino) { Remove-Item -Path $destino -Recurse -Force }
        Copy-Item -Path (Join-Path $PastaCopia $sub) -Destination $destino -Recurse -Force
    }
    # Recria as tarefas apontando para o exe da versão anterior.
    $tarefas = Join-Path $PastaInstalacao 'service\tarefas-openvspe.ps1'
    if (Test-Path $tarefas) { & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $tarefas -PastaInstalacao $PastaInstalacao | Out-Null }
    Log 'Versão anterior restaurada.'
}

# Abre a tela na sessão de quem está logado (este script roda como SYSTEM, fora da sessão do usuário).
function Abrir-Para-Usuario {
    $exe = Get-ChildItem -Path (Join-Path $PastaInstalacao 'ui') -Filter 'OpenVSPE_V*.exe' -File |
        Sort-Object { Ler-Versao $_.Name } -Descending | Select-Object -First 1
    if (-not $exe) { return }

    $usuarios = Get-CimInstance Win32_Process -Filter "Name='explorer.exe'" -ErrorAction SilentlyContinue | ForEach-Object {
        $dono = Invoke-CimMethod -InputObject $_ -MethodName GetOwner -ErrorAction SilentlyContinue
        if ($dono -and $dono.ReturnValue -eq 0) { "$($dono.Domain)\$($dono.User)" }
    } | Select-Object -Unique
    if (-not $usuarios) { Log 'Ninguém logado: o OpenVSPE abre sozinho no próximo logon.'; return }

    $servico = New-Object -ComObject Schedule.Service
    $servico.Connect()
    $pasta = $servico.GetFolder('\OpenVSPE')
    $esc = { param($t) [System.Security.SecurityElement]::Escape($t) }
    foreach ($usuario in $usuarios) {
        $xml = @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <Principals><Principal id="Author"><UserId>$(& $esc $usuario)</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>
  <Settings><AllowStartOnDemand>true</AllowStartOnDemand><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><AllowHardTerminate>false</AllowHardTerminate></Settings>
  <Actions Context="Author"><Exec><Command>$(& $esc $exe.FullName)</Command><WorkingDirectory>$(& $esc $exe.DirectoryName)</WorkingDirectory></Exec></Actions>
</Task>
"@
        try {
            # 3 = token interativo: roda na sessão aberta do usuário, sem senha.
            $tarefa = $pasta.RegisterTask('AbrirAposAtualizar', $xml, 6, $usuario, $null, 3, $null)
            $tarefa.Run($null) | Out-Null
            Start-Sleep -Seconds 5
            $pasta.DeleteTask('AbrirAposAtualizar', 0)
            Log "OpenVSPE aberto para $usuario."
        } catch {
            Log "Não deu para abrir o OpenVSPE para ${usuario}: $($_.Exception.Message)"
        }
    }
}

function Instalar([version]$v, [version]$atual) {
    $pasta = Pasta-Da-Versao $v
    $tentativa = (Tentativas $v) + 1
    Set-Content -Path (Join-Path $pasta 'tentativas.txt') -Value $tentativa
    Log "Instalando a versão $v (atual: $atual, tentativa $tentativa de $MaxTentativas)..."

    # Cópia da versão atual, para voltar se der errado.
    if (Test-Path $PastaCopia) { Remove-Item -Path $PastaCopia -Recurse -Force }
    New-Item -ItemType Directory -Path $PastaCopia -Force | Out-Null
    foreach ($sub in 'ui', 'service') {
        $origem = Join-Path $PastaInstalacao $sub
        if (Test-Path $origem) { Copy-Item -Path $origem -Destination (Join-Path $PastaCopia $sub) -Recurse -Force }
    }

    $logSetup = Join-Path $PastaDados "instalador-V$v.log"
    $setup = Join-Path $pasta "OpenVSPE_V$v.exe"
    $processo = Start-Process -FilePath $setup -ArgumentList '--silencioso', '--log', "`"$logSetup`"" -WorkingDirectory $pasta -PassThru -WindowStyle Hidden
    if (-not $processo.WaitForExit(10 * 60 * 1000)) {
        try { $processo.Kill() } catch { }
        $codigo = -1
        Log 'O instalador passou de 10 minutos e foi encerrado.'
    } else {
        $codigo = $processo.ExitCode
    }
    if (Test-Path $logSetup) { Get-Content $logSetup -Encoding UTF8 | ForEach-Object { Log "  instalador: $_" } }

    $ok = $codigo -eq 0 `
        -and (Test-Path (Join-Path $PastaInstalacao "ui\OpenVSPE_V$v.exe")) `
        -and (Test-Path (Join-Path $PastaInstalacao 'service\OpenVSPE.Service.exe'))

    if (-not $ok) {
        Log "Falha ao instalar a versão $v (código $codigo)."
        if ((Test-Path (Join-Path $PastaCopia 'ui')) -and (Test-Path (Join-Path $PastaCopia 'service'))) { Voltar-Copia }
        if ($tentativa -ge $MaxTentativas) { Log "A versão $v falhou $MaxTentativas vezes: não será tentada de novo. Chame o suporte." }
        Abrir-Para-Usuario
        return $false
    }

    Log "Versão $v instalada."
    Remove-Item -Path $pasta, $PastaCopia, $logSetup -Recurse -Force -ErrorAction SilentlyContinue
    Abrir-Para-Usuario
    return $true
}

# Apaga pastas de versões que já não servem (iguais ou mais antigas que a instalada).
function Limpar-Antigas([version]$atual) {
    Get-ChildItem -Path $PastaDados -Directory -Filter 'V*' -ErrorAction SilentlyContinue | ForEach-Object {
        $v = Ler-Versao $_.Name
        if ($v -and $atual -and $v -le $atual) { Remove-Item -Path $_.FullName -Recurse -Force -ErrorAction SilentlyContinue }
    }
    Remove-Item -Path (Join-Path $PastaDados '*.baixando') -Force -ErrorAction SilentlyContinue
}

# ------------------------------------------------------------------
Cortar-Log
try {
    $atual = Versao-Instalada
    if (-not $atual) { Log "OpenVSPE não encontrado em $PastaInstalacao."; exit 1 }
    Limpar-Antigas $atual

    # Instalação a partir de um zip local (teste ou atualização à mão).
    if ($Pacote) {
        $v = Ler-Versao (Split-Path -Leaf $Pacote)
        if (-not $v) { throw "Não deu para ler a versão no nome do arquivo $Pacote (esperado OpenVSPE_VX.Y.Z.zip)." }
        Extrair-Pacote $Pacote $v
        if ($v -le $atual) { Log "A versão $v não é mais nova que a instalada ($atual)."; exit 0 }
        if (Instalar $v $atual) { exit 0 } else { exit 1 }
    }

    if (-not $SoVerificar -and -not $SoBaixar) {
        # 1. Versão já baixada num boot anterior: instala sem depender da internet.
        $pronta = Versao-Pronta
        if ($pronta -and $pronta -gt $atual -and (Tentativas $pronta) -lt $MaxTentativas -and (Logo-Apos-Ligar)) {
            if (Instalar $pronta $atual) { $atual = $pronta }
        }
    }

    # 2. Procura versão nova no GitHub.
    $release = Buscar-UltimaRelease
    $ultima = Ler-Versao $release.tag_name
    if (-not $ultima) { throw "Não deu para ler a versão da Release '$($release.tag_name)'." }
    if ($ultima -le $atual) { Log "Já está na última versão ($atual)."; exit 0 }
    Log "Versão nova no GitHub: $ultima (instalada: $atual)."
    if ($SoVerificar) { exit 0 }

    if (-not (Esta-Pronta $ultima)) { Baixar-Versao $release $ultima }
    if ($SoBaixar) { exit 0 }
    if ((Tentativas $ultima) -ge $MaxTentativas) { exit 1 }

    # 3. Ainda no começo do boot: instala já. Senão, fica para o próximo boot.
    if (Logo-Apos-Ligar) {
        if (Instalar $ultima $atual) { exit 0 } else { exit 1 }
    }
    Log "Passou do começo do boot: a versão $ultima será instalada quando o computador ligar de novo."
    exit 0
} catch {
    Log "Erro: $($_.Exception.Message)"
    exit 1
}
