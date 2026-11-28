# Lyra HR

نرم‌افزار ویندوزی مدیریت کارکنان و حضور و غیاب مبتنی بر ESP32 + MicroPython + حسگر اثر انگشت AS608.

## وضعیت فعلی

نسخه MVP اولیه در شاخه feature/windows-desktop-mvp توسعه داده شده است. این شاخه شامل برنامه WPF فارسی، پایگاه داده محلی SQLite، اتصال سریال به ESP32، مدیریت کارکنان، ثبت ورود/خروج، ثبت و حذف اثر انگشت، خروجی CSV و Excel و گردش ساخت Installer ویندوز است.

**توجه:** ساخت موفق در CI به معنی تأیید عملکرد روی سخت‌افزار واقعی نیست. اتصال به ESP32 و AS608، ثبت اثر انگشت و سناریوهای قطع و وصل باید با دستگاه واقعی آزمایش شوند.

## شروع توسعه

نیازمندی: Windows 10/11 x64 و .NET 8 SDK.

    dotnet restore src/LyraHR.Desktop/LyraHR.Desktop.csproj
    dotnet run --project src/LyraHR.Desktop/LyraHR.Desktop.csproj

راهنمای توسعه: [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)

سند مشخصات محصول و پروتکل: [docs/PRODUCT-SPEC.md](docs/PRODUCT-SPEC.md)

وضعیت پیاده‌سازی و موارد باقی‌مانده: [docs/IMPLEMENTATION-STATUS.md](docs/IMPLEMENTATION-STATUS.md)

فایل‌های Firmware مرجع:
- [boot.py](docs/firmware/boot.py)
- [main.py](docs/firmware/main.py)

## پروتکل دستگاه

- ارتباط USB Serial با سرعت 115200.
- پیام‌ها JSON و هر پیام در یک خط.
- فرمان‌های فعلی: ping، enroll و delete.
- Firmware فقط شناسه اثر انگشت را گزارش می‌کند؛ تشخیص ورود یا خروج توسط برنامه ویندوز و با سیاست تناوبی انجام می‌شود.

## خروجی ویندوز

Workflow با نام Lyra HR Windows Desktop در GitHub Actions، برنامه self-contained ویندوز x64 و Installer را می‌سازد. Artifact آخرین اجرای موفق از تب Actions قابل دریافت است.
