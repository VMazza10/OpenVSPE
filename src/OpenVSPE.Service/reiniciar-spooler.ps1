# ===================================================================
# OpenVSPE - Reinicia o Spooler do Windows e limpa a fila de impressão.
# Roda como SYSTEM pela tarefa agendada \OpenVSPE\ReiniciarSpooler,
# disparada pelo motor do OpenVSPE quando a fila trava e reimprimir não resolveu.
# O motor reenvia sozinho os impressos que estavam na fila.
# ===================================================================
$pasta = Join-Path $env:ProgramData 'OpenVSPE'
$log = Join-Path $pasta 'logs\spooler-recuperacao.txt'
$fim = Join-Path $pasta 'spooler-fim.txt'
New-Item -ItemType Directory -Force -Path (Split-Path $log) | Out-Null

function Log($msg) {
    try {
        if ((Test-Path $log) -and (Get-Item $log).Length -gt 1MB) { Remove-Item $log -Force }
        "$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') $msg" | Add-Content -Path $log -Encoding UTF8
    } catch { }
}

try {
    Log 'Reiniciando o Spooler...'
    Stop-Service -Name Spooler -Force -ErrorAction Stop
    (Get-Service -Name Spooler).WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30))

    $fila = Join-Path $env:SystemRoot 'System32\spool\PRINTERS'
    $arquivos = @(Get-ChildItem -Path $fila -File -ErrorAction SilentlyContinue)
    $arquivos | Remove-Item -Force -ErrorAction SilentlyContinue
    Log "Fila limpa ($($arquivos.Count) arquivo(s))."

    Start-Service -Name Spooler -ErrorAction Stop
    (Get-Service -Name Spooler).WaitForStatus('Running', [TimeSpan]::FromSeconds(30))
    Log 'Spooler reiniciado.'
    Set-Content -Path $fim -Value 'ok' -Encoding UTF8
    exit 0
}
catch {
    Log "Erro: $_"
    try { Start-Service -Name Spooler -ErrorAction SilentlyContinue } catch { }
    Set-Content -Path $fim -Value "erro: $_" -Encoding UTF8
    exit 1
}
