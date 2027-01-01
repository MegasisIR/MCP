# MCP Talk با .NET 10

سرور با پروتکل MCP روی `stdio` اجرا می‌شود. نسخهٔ TypeScript در پوشهٔ والد قرار دارد.
نسخهٔ .NET از همان فایل‌های نشست استفاده می‌کند و برای اجرا به Node.js نیاز ندارد.
فایل‌های مهارت از پوشهٔ `../skills` هنگام ساخت و انتشار کپی می‌شوند.

## اجرا در PowerShell

از پوشهٔ `D:\Code\MCP-Talk-main\dotnet` با SDK دات‌نت ۱۰:

```powershell
dotnet restore McpTalk.slnx --locked-mode
dotnet build McpTalk.slnx --no-restore
dotnet test McpTalk.slnx --no-build
dotnet publish src/Talk.Server -c Release -o ./publish --no-restore
```

اگر نشست قبلی دارید، ابتدا `status` را اجرا کنید. برای ورود، Chrome باید نصب باشد.
ورود SSO و کد یک‌بارمصرف را خودتان در پنجرهٔ Chrome انجام می‌دهید. پس از تأیید نشست،
کوکی‌های دامنهٔ Talk و توکن در پوشهٔ تنظیمات ذخیره می‌شوند.

```powershell
dotnet ./publish/Talk.Server.dll login
dotnet ./publish/Talk.Server.dll status
dotnet ./publish/Talk.Server.dll smoke
```

`smoke` به Talk متصل می‌شود، پروفایل و گفتگوها را می‌خواند و هر دو شرط نوشتن را
با فراخوانی‌های مسدودشده بررسی می‌کند. تست‌های `dotnet test` آفلاین هستند.
برای ثبت ترافیک تشخیصی، فرمان `dotnet ./publish/Talk.Server.dll capture` را اجرا کنید.
فایل‌های JSONL در `captures/` ذخیره می‌شوند. مقادیر احراز هویت ماسک می‌شوند، اما
متن گفتگوها ممکن است در خروجی باقی بماند.

## اتصال به کلاینت MCP

نمونهٔ تنظیمات با دسترسی خواندن:

```json
{
  "mcpServers": {
    "talk": {
      "command": "dotnet",
      "args": ["D:/Code/MCP-Talk-main/dotnet/publish/Talk.Server.dll"],
      "env": { "TALK_ALLOW_WRITES": "0" }
    }
  }
}
```

بدون آرگومان یا با `serve`، سرور فقط پیام‌های MCP را در stdout می‌نویسد.
۲۴ ابزار شامل ۸ ابزار خواندن، `talk_reconnect` و ۱۵ ابزار نوشتنی در دسترس‌اند.
برای هر تغییر، هم `TALK_ALLOW_WRITES=1` و هم `confirm: true` در همان فراخوانی لازم است.
هدف و متن دقیق تغییر باید پیش از تأیید به کاربر نمایش داده شود. فهرست ابزارها در
[راهنمای پروژه](../README.md) و روش کار در مهارت‌های `talk` و `persian-message` آمده است.

## تنظیمات و لاگ

پیش‌فرض پوشهٔ نشست `~/.config/mcp-talk` است. متغیرهای محیطی بر `config.json` اولویت دارند.

| متغیر | کاربرد |
| --- | --- |
| `TALK_CONFIG_DIR` | پوشهٔ تنظیمات، کوکی‌ها، توکن و لاگ |
| `TALK_BASE_URL` | جایگزین `baseUrl` برای وب و احراز هویت |
| `TALK_PROFILE_DIR` | جایگزین `profileDir` برای پروفایل ورود |
| `TALK_SOCKET` | جایگزین `socketAddress` برای WebSocket |
| `TALK_TOKEN` | توکن مستقیم، با اولویت بالاتر از کش و کوکی |
| `TALK_ALLOW_WRITES` | فقط مقدار `1` اجازهٔ نوشتن می‌دهد |

Serilog در `logs/talk-YYYYMMDD.clef` زیر پوشهٔ نشست، نام ابزار و نوع خطا را به صورت
JSON فشرده ثبت می‌کند. ورودی ابزار و متن پیام در رخدادهای ابزار ثبت نمی‌شوند.
فایل روزانه یا پس از ۱۰ مگابایت عوض می‌شود و حداکثر ۱۴ فایل نگهداری می‌شود.
مسیر را با `Serilog__WriteTo__0__Args__path` و سطح ثبت را با
`Serilog__MinimumLevel__Default` تغییر دهید. تنظیمات در
[appsettings.json](src/Talk.Server/appsettings.json) هستند.

## ساختار

- `Talk.Core`: قراردادهای ارتباطی، عملیات گفتگو، پیام، گروه و مخاطب.
- `Talk.Infrastructure`: نشست، SSO، WebSocket، PodSpace و ثبت ترافیک.
- `Talk.Server`: Generic Host، ثبت سرویس‌ها، ابزارهای MCP، قفل نوشتن و مهارت‌ها.
- `Talk.Tests`: تست قرارداد stdio، قفل نوشتن، فریم‌های سوکت محلی و پاسخ‌های ساختگی HTTP.

در ModelContextProtocol 1.1.0، فیلتر پیام سه درخواست `skills/list`، `skills/get` و
`resources/directory/read` را به کاتالوگ مهارت‌ها هدایت می‌کند. خواندن منابع با
`resources/read` انجام می‌شود. برای جزئیات پروتکل، [مرجع Talk](../skills/talk/references/api.md) را ببینید.
