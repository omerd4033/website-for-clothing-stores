# Docker kullanmadan Windows'ta yerel PostgreSQL'i başlatır/durdurur.
# Kullanım:  .\scripts\yerel-db.ps1 start | stop | status
# Not: log dosyası veri klasörünün DIŞINDA tutulur; içeride tutulunca çökme sonrası kurtarma
# "sharing violation" hatasıyla başarısız olur.
param([ValidateSet("start", "stop", "status")][string]$Komut = "start")

$bin = "C:\Program Files\PostgreSQL\17\bin"
$root = Split-Path $PSScriptRoot -Parent
$data = Join-Path $root ".pgdata"
$logDir = Join-Path $root ".pglog"
New-Item -ItemType Directory -Force $logDir | Out-Null

switch ($Komut) {
  "start" {
    # pg_ctl'i ayrı süreçte başlat: aynı konsola bağlanırsa kabuk kapanana kadar bekler.
    Start-Process -FilePath "$bin\pg_ctl.exe" -ArgumentList "-D", $data, "-l", (Join-Path $logDir "server.log"), "start" -WindowStyle Hidden
    Start-Sleep 3
    & "$bin\pg_ctl.exe" -D $data status
  }
  "stop" { & "$bin\pg_ctl.exe" -D $data stop -m fast }
  "status" { & "$bin\pg_ctl.exe" -D $data status }
}
