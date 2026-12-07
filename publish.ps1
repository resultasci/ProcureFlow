<#
.SYNOPSIS
    ProcureFlow'u başka bir bilgisayara kurulabilecek tek bir zip paketi olarak hazırlar.

.DESCRIPTION
    - Testleri çalıştırır (-SkipTests ile atlanabilir).
    - Uygulamayı .NET kurulu olmayan bilgisayarlarda da çalışacak şekilde (self-contained, win-x64) yayınlar.
    - Gizli bilgi içerebilecek appsettings.json dosyasını pakete KOYMAZ; yalnızca örnek ayar dosyası gider.
    - artifacts\ProcureFlow-win-x64.zip dosyasını üretir.

    Hedef bilgisayarda: zip'i bir klasöre açın, ProcureFlow.WinUI.exe'yi çalıştırın. Veritabanına ulaşılamazsa
    kurulum ekranı açılır (LocalDB veya SQL Server seçilir, bağlantı test edilir); veritabanı ilk açılışta
    otomatik oluşturulur.

.EXAMPLE
    .\publish.ps1
    .\publish.ps1 -SkipTests
#>
param(
    [switch]$SkipTests,
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$project = Join-Path $root "src\ProcureFlow.WinUI\ProcureFlow.WinUI.csproj"
$output = Join-Path $root "artifacts\publish\$Runtime"
$zip = Join-Path $root "artifacts\ProcureFlow-$Runtime.zip"

if (-not $SkipTests) {
    Write-Host "Testler çalıştırılıyor..." -ForegroundColor Cyan
    dotnet test (Join-Path $root "ProcureFlow.sln") -c Release --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "Testler başarısız; paket oluşturulmadı." }
}

Write-Host "Yayınlanıyor ($Runtime, self-contained)..." -ForegroundColor Cyan
if (Test-Path $output) { Remove-Item $output -Recurse -Force }
dotnet publish $project -c Release -r $Runtime --self-contained true -o $output --nologo -v q `
    -p:PublishReadyToRun=true -p:DebugType=None -p:DebugSymbols=false
if ($LASTEXITCODE -ne 0) { throw "dotnet publish başarısız." }

# Gizli bilgiler (API anahtarı, bağlantı dizesi parolası) pakete girmesin.
Get-ChildItem $output -Filter "appsettings*.json" | Where-Object { $_.Name -ne "appsettings.example.json" } | Remove-Item -Force

@"
ProcureFlow - Kurulum
=====================

1. Bu klasörü istediğiniz bir yere kopyalayın (ör. Belgeler\ProcureFlow).
2. ProcureFlow.WinUI.exe dosyasını çalıştırın. .NET kurmanıza gerek yoktur.
3. Bilgisayarda SQL Server LocalDB varsa veritabanı otomatik oluşturulur ve örnek verilerle açılır.
   Yoksa "Veritabanı Kurulumu" ekranı açılır:
   - LocalDB'yi kurmak için ekrandaki bağlantıyı kullanın (ücretsiz, tek kullanıcı için önerilir), veya
   - ağdaki bir SQL Server sunucusunun adını girin (birden fazla kişi aynı veriyi kullanacaksa).
   "Bağlantıyı Test Et" ile deneyip "Kaydet ve Başlat"a basın.
4. Demo hesaplar: admin / Admin123!  ·  satinalma / Satin123!  (canlı kullanımdan önce parolaları değiştirin).

İsteğe bağlı ayarlar (yapay zeka anahtarı, e-posta) için README'deki "Yapılandırma" bölümüne bakın.
Ayarlar %LOCALAPPDATA%\ProcureFlow\appsettings.json dosyasında tutulur.
"@ | Set-Content -Path (Join-Path $output "KURULUM.txt") -Encoding UTF8

if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $output "*") -DestinationPath $zip -CompressionLevel Optimal

$sizeMb = [math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Host "Hazır: $zip ($sizeMb MB)" -ForegroundColor Green
