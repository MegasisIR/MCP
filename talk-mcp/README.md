# MCP Talk با .NET 10

MCP Talk ابزارهای پیام‌رسان POD Talk را از طریق Streamable HTTP ارائه می‌کند. سرور محلی است و نشانی پیش‌فرض آن `http://127.0.0.1:5080/mcp` است.

## ۱. اجرای سرور

از ریشهٔ مخزن، با SDK دات‌نت ۱۰ در PowerShell اجرا کنید:

```powershell
dotnet run --project src/Talk.Server -- serve
```

این ترمینال را باز نگه دارید. برای پایان دادن به سرور، `Ctrl+C` را بزنید. برای تغییر پورت، مثلاً به ۵۰۸۱، پیش از اجرای سرور `$env:Talk__McpPort = "5081"` را تنظیم کنید و همان پورت را در نشانی کلاینت بگذارید.

سرور فقط روی `127.0.0.1` گوش می‌دهد و برای دسترسی از کلاینت‌های مورد اعتماد روی همان دستگاه طراحی شده است. نشست Talk بین کلاینت‌های محلی مشترک است.

## ۲. اتصال کلاینت MCP

در کلاینتی که Streamable HTTP را پشتیبانی می‌کند، یک سرور HTTP با نشانی `http://127.0.0.1:5080/mcp` اضافه کنید. برای نمونه، در VS Code فایل `.vscode/mcp.json` را با این محتوا بسازید و سرور `talk` را از همان فایل Start کنید:

```json
{
  "servers": {
    "talk": {
      "type": "http",
      "url": "http://127.0.0.1:5080/mcp"
    }
  }
}
```

برای بررسی اتصال بدون کلاینت جداگانه، در ترمینال دوم اجرا کنید:

```powershell
dotnet run --project src/Talk.Server -- smoke
```

این فرمان فهرست ابزارها، منابع راهنما و قفل نوشتن را بررسی می‌کند و به حساب Talk وصل نمی‌شود. اگر پورت را تغییر داده‌اید، `Talk__McpPort` را در این ترمینال هم تنظیم کنید.

### تست با MCP Inspector

سرور دات‌نت را روشن نگه دارید. در PowerShell دوم، روی همان دستگاه، با Node.js 22.7.5 یا بالاتر نسخهٔ ۱ Inspector را اجرا کنید:

```powershell
npx.cmd @modelcontextprotocol/inspector@v1-latest
```

نشانی‌ای را که Inspector در ترمینال چاپ می‌کند باز کنید. در Inspector، نوع اتصال را **Streamable HTTP**، نشانی سرور را `http://127.0.0.1:5080/mcp` و گزینهٔ **Connection Type** را **Via Proxy** بگذارید. سپس **Connect → Tools → List Tools** را بزنید. دیدن ۲۴ ابزار، اتصال را بدون نیاز به ورود به Talk تأیید می‌کند. گزینهٔ **Direct** برای این سرور محلی کار نمی‌کند، چون سرور درخواست مستقیم مرورگر از مبدأ دیگری را رد می‌کند.

برای دیدن فهرست ابزارها در خود ترمینال:

```powershell
npx.cmd @modelcontextprotocol/inspector@v1-latest --cli http://127.0.0.1:5080/mcp --transport http --method tools/list
```

## ۳. ورود به Talk و استفاده از ابزارها

برای خواندن گفتگوهای واقعی، یک بار از ترمینال دوم وارد شوید. فرمان `login` به Chrome نیاز دارد؛ ورود SSO و کد یک‌بارمصرف را در پنجرهٔ مرورگر وارد کنید:

```powershell
dotnet run --project src/Talk.Server -- login
dotnet run --project src/Talk.Server -- status
```

در کلاینت MCP ابتدا `talk_auth_status` را صدا بزنید. بعد می‌توانید از کلاینت بخواهید «۵ گفتگوی آخرم را با `talk_threads` نشان بده». برای خواندن پیام‌ها، شناسهٔ گفتگو را از همان خروجی بردارید و به `talk_history` بدهید. `smoke --live` همین مسیر خواندن را از طریق MCP بررسی می‌کند.

نوشتن پیش‌فرض غیرفعال است. برای ارسال یا ویرایش واقعی، سرور را با `$env:TALK_ALLOW_WRITES = "1"` دوباره اجرا کنید. کلاینت باید پیش از فراخوانی با `confirm: true` هدف و محتوای دقیق تغییر را برای تأیید به کاربر نشان دهد.

## تنظیمات و لاگ

| متغیر محیطی | کاربرد |
| --- | --- |
| `Talk__McpPort` | پورت HTTP محلی؛ پیش‌فرض ۵۰۸۰ |
| `TALK_CONFIG_DIR` | مسیر تنظیمات و نشست؛ پیش‌فرض `~/.config/mcp-talk` |
| `TALK_ALLOW_WRITES` | فعال کردن نوشتن با مقدار `1` |
| `TALK_BASE_URL`، `TALK_SOCKET` | تغییر نشانی وب یا WebSocket سرویس Talk |
| `TALK_PROFILE_DIR` | مسیر پروفایل Chrome برای ورود |
| `TALK_TOKEN` | توکن Talk، در صورت استفاده به جای نشست ذخیره‌شده |

اگر `TALK_CONFIG_DIR` را تغییر می‌دهید، آن را برای سرور و فرمان `login` یکسان تنظیم کنید. لاگ‌ها در `logs/talk-*.clef` زیر همین پوشه ذخیره می‌شوند. فهرست مسیرهای استفاده و توضیح ابزارها در [راهنمای Talk](src/Talk.Server/skills/talk/SKILL.md) آمده است.

## ساخت و تست

```powershell
dotnet restore McpTalk.slnx --locked-mode
dotnet test McpTalk.slnx --no-restore
dotnet publish src/Talk.Server -c Release --no-restore
dotnet ./src/Talk.Server/bin/Release/net10.0/publish/Talk.Server.dll serve
```

تست‌ها از نشست یا سرویس واقعی Talk استفاده نمی‌کنند. برای اجرا از فایل منتشرشده، می‌توانید `serve` را در آخرین فرمان با `login`، `status` یا `smoke` جایگزین کنید. پوشهٔ `publish/` در ریشه، خروجی قدیمی است؛ از خروجی تازهٔ فرمان بالا استفاده کنید.
