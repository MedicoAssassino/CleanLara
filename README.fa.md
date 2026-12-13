<div dir="rtl">

# CleanLara

یک ابزار سبک، پرتابل و سریع برای مدیریت محیط توسعه وب محلی در ویندوز، ساخته‌شده با **NET 8 WPF.**.

[English](README.md)

## ویژگی‌ها

- **پرتابل و ایزوله**: از هر مسیری (مثلاً `C:\CleanLara` یا `D:\CleanLara`) بدون شلوغ‌کردن رجیستری ویندوز یا `PATH` سیستم اجرا می‌شود.
- **مدیریت سرویس‌ها**: راه‌اندازی، توقف و پایش وب‌سرورهای محلی (Nginx / Apache)، PHP و پایگاه‌داده (MySQL / MariaDB) از طریق داشبورد یکپارچه یا آیکون سینی سیستم (System Tray).
- **هاست مجازی خودکار و SSL محلی**: ساخت خودکار تنظیمات هاست مجازی با دامنه `*.test` و ثبت در فایل `hosts` برای پروژه‌های داخل `www\`، همراه با HTTPS محلی با استفاده از `etc\ssl\cleanlara.crt` و `etc\ssl\cleanlara.key`.
- **به‌روزرسانی قابل تنظیم هسته**: بررسی مخزن گیت‌هاب تنظیم‌شده (`GitHubRepo` در فایل `usr\cleanlara.ini`) برای دریافت به‌روزرسانی‌های هسته با قابلیت ادامه دانلود و بررسی صحت CRC32.
- **سبک و بدون افزونه‌های اضافی**: رابط کاربری بومی ویندوز با مصرف منابع بسیار کم.

## ساختار پوشه‌ها

```text
CleanLara\
├── CleanLara.exe              # برنامه اصلی .NET 8 WPF
├── bin\                       # باینری‌های اجرایی (PHP، Nginx، Apache، MySQL و ...)
├── etc\                       # تنظیمات سرویس‌ها و گواهی‌های SSL (etc\ssl\cleanlara.crt)
├── usr\                       # تنظیمات کاربر (usr\cleanlara.ini) و نسخه هسته
├── www\                       # ریشه پروژه‌های وب محلی
├── src\                       # کد منبع C# / .NET 8 WPF (CleanLara.sln)
├── installer\                 # اسکریپت نصاب Inno Setup (CleanLara.iss)
└── scripts\                   # اسکریپت ساخت نسخه انتشار (build-release.ps1)
```

## نصب

### روش اول: نصاب ویندوز (Installer)
1. فایل‌های `CleanLara-Setup.exe` و `SHA256SUMS.txt` را از صفحه [Releases](https://github.com/MedicoAssassino/CleanLara/releases) دانلود کنید.
2. صحت فایل را با بررسی هش SHA-256 (توصیه‌شده) تأیید کنید:
   ```powershell
   Get-FileHash .\CleanLara-Setup.exe -Algorithm SHA256
   ```
   خروجی را با مقدار ثبت‌شده در `SHA256SUMS.txt` مقایسه نمایید.
3. فایل `CleanLara-Setup.exe` را اجرا کنید (مسیر پیش‌فرض: `C:\CleanLara` یا درایو دلخواه شما).
   - نصاب به‌صورت خودکار نصب بودن **Microsoft .NET 8 Desktop Runtime (x64)** را بررسی می‌کند و در صورت نبود آن، لینک دانلود رسمی مایکروسافت را باز خواهد کرد.
4. برنامه **CleanLara** را از میانبر دسکتاپ یا منوی استارت اجرا کنید.

### روش دوم: نسخه پرتابل (Portable ZIP)
1. فایل‌های `CleanLara-Portable.zip` و `SHA256SUMS.txt` را از صفحه [Releases](https://github.com/MedicoAssassino/CleanLara/releases) دانلود کنید.
2. هش SHA-256 فایل را (`Get-FileHash .\CleanLara-Portable.zip -Algorithm SHA256`) با `SHA256SUMS.txt` تطبیق دهید.
3. آن را در یک مسیر بدون فاصله (مانند `D:\CleanLara`) از حالت فشرده خارج کنید.
4. فایل `CleanLara.exe` را اجرا کنید (نیازمند .NET 8 Desktop Runtime).

## هاست‌های مجازی (Virtual Hosts) و HTTPS

1. پوشه پروژه خود را داخل `www\` قرار دهید؛ مثلاً `www\my-site` (دارای `index.php` یا `index.html` یا زیرپوشه `public\`).
2. قابلیت **Auto Virtual Hosts** را در CleanLara فعال کنید یا همگام‌سازی هاست‌های مجازی را اجرا نمایید.
3. CleanLara تنظیمات وب‌سرور را برای پروژه شما می‌سازد و دامنه `my-site.test` را به فایل `hosts` ویندوز اضافه می‌کند.
4. برای استفاده از HTTPS محلی، گواهی `etc\ssl\cleanlara.crt` را در بخش Trusted Root Certification Authorities ویندوز نصب کنید؛ CleanLara از آن در کنار `etc\ssl\cleanlara.key` استفاده می‌کند.

## پیکربندی (`usr\cleanlara.ini`)

تمام تنظیمات برنامه شامل پورت‌ها، وب‌سرور فعال، نسخه PHP و مقدار `GitHubRepo=MedicoAssassino/CleanLara` (برای بررسی به‌روزرسانی‌های هسته) در فایل `usr\cleanlara.ini` در کنار `CleanLara.exe` ذخیره می‌شود.

## ساخت و انتشار (Building & Releasing)

### پیش‌نیازها
- [NET 8 SDK.](https://dotnet.microsoft.com/download/dotnet/8.0) (ویندوز)
- [Inno Setup 6](https://jrsoftware.org/isinfo.php) (`ISCC.exe`، اختیاری — فقط برای ساخت فایل `CleanLara-Setup.exe`)

### ساخت محلی
مخزن را کلون کرده و اسکریپت انتشار را از ریشه مخزن اجرا کنید:

```powershell
git clone https://github.com/MedicoAssassino/CleanLara.git
cd CleanLara
.\scripts\build-release.ps1 -Version "1.0.0"
```

این اسکریپت:
1. پروژه `src\CleanLara\CleanLara.csproj` را در حالت `Release` (`win-x64`) روی ریشه مخزن پابلیش می‌کند.
2. فایل `dist\CleanLara-Portable.zip` را می‌سازد.
3. در صورت نصب بودن `ISCC.exe`، اسکریپت `installer\CleanLara.iss` را به `dist\CleanLara-Setup.exe` کامپایل می‌کند.
4. فایل `dist\SHA256SUMS.txt` را برای تایید اعتبار خروجی‌ها تولید می‌کند.

### انتشار خودکار در GitHub
با پوش کردن یک تگ نسخه (مثلاً `v1.0.0`)، ورک‌فلو [`.github/workflows/release.yml`](https://github.com/MedicoAssassino/CleanLara/blob/main/.github/workflows/release.yml) اجرا می‌شود، برنامه .NET 8 WPF را می‌سازد، فایل‌های `CleanLara-Portable.zip`، `CleanLara-Setup.exe` و `SHA256SUMS.txt` را تولید کرده (همراه با امضای دیجیتال اختیاری در صورت تنظیم `WINDOWS_SIGN_CERT_BASE64`) و به صفحه GitHub Release پیوست می‌نماید.

## مجوز (License)

این پروژه تحت مجوز [MIT](LICENSE) منتشر شده است.

</div>
