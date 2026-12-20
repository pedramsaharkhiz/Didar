# ریفکتور تدریجی ثبت Activity در CRM

این مخزن پاسخ تسک فنی «ریفکتور تدریجی» است. API قدیمی هنگام ثبت Activity، اعلان داخلی و Webhook را هم در همان درخواست انجام می‌داد. در نسخه‌ی جدید، API فقط کارهای ضروری را در یک تراکنش انجام می‌دهد و اعلان و Webhook را برنامه‌ی جدای Worker انجام می‌دهد. تصمیم‌های معماری و ترتیب مهاجرت در [ARCHITECTURE.md](ARCHITECTURE.md) آمده است.

## پیش‌نیازها

- .NET 10 SDK
- Docker (برای SQL Server و اجرای تست‌ها)

## راه‌اندازی

۱. SQL Server را بالا بیاورید:

```bash
docker compose up -d
```

۲. اسکریپت‌های دیتابیس را اجرا کنید. اجرای چندباره‌ی این دستور بی‌خطر است:

```bash
dotnet run --project src/Crm.Migrator -- migrate
```

۳. (اختیاری) داده‌ی قدیمی بسازید، Backfill را اجرا و نتیجه را بررسی کنید:

```bash
dotnet run --project src/Crm.Migrator -- seed 1000000
```

```bash
dotnet run --project src/Crm.Migrator -- backfill
```

```bash
dotnet run --project src/Crm.Migrator -- verify
```

۴. API و Worker را در دو ترمینال جدا اجرا کنید:

```bash
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/Crm.Api
```

```bash
dotnet run --project src/Crm.Worker
```

۵. یک Activity ثبت کنید. اگر `seed` را اجرا نکرده‌اید، اول یک مخاطب بسازید (مثلاً `INSERT INTO cntContact (TenantId) VALUES (1)`):

```bash
curl -i -X POST http://localhost:5080/api/activities -H "X-Tenant-Id: 1" -H "Content-Type: application/json" -d '{"contactId": 1, "title": "Call with customer", "requestKey": "abc-123"}'
```

در محیط Development، خود API یک گیرنده‌ی آزمایشی Webhook در `/dev/webhook-receiver` دارد و Worker به‌طور پیش‌فرض به همان‌جا ارسال می‌کند.

## دستورهای Migrator

| دستور | کار |
|---|---|
| `migrate` | اجرای اسکریپت‌های `db/migrations` |
| `backfill [batchSize]` | انتقال وضعیت ستون‌های قدیمی به `crmActivityDelivery`، از آخرین Checkpoint |
| `backfill-restart` | اجرای Backfill از ردیف اول |
| `verify` | بررسی صحت مهاجرت؛ در صورت مشکل exit code برابر ۱ |
| `retry-failed` | برگرداندن Deliveryهای `Failed` به صف |
| `contract` | حذف ستون‌های قدیمی (`db/contract`)؛ بازگشت‌ناپذیر |
| `seed [count]` | فقط محیط محلی: ساخت داده‌ی قدیمی |

## اجرای تست‌ها

```bash
dotnet test
```

تست‌ها با Testcontainers یک SQL Server واقعی در Docker بالا می‌آورند و هر تست دیتابیس خالی خودش را دارد. از دیتابیس درون‌حافظه‌ای استفاده نشده، چون Unique Index و قفل‌ها را شبیه SQL Server رعایت نمی‌کند و تست‌های هم‌زمانی را بی‌معنا می‌کند.

| تست | چه چیزی را ثابت می‌کند |
|---|---|
| `Concurrent_requests_with_the_same_RequestKey_create_exactly_one_activity` | ۲۰ درخواست هم‌زمان با یک کلید فقط یک Activity می‌سازند |
| `Same_RequestKey_in_another_tenant_is_a_different_activity` | کلید در محدوده‌ی هر Tenant یکتاست |
| `Reusing_a_RequestKey_with_different_data_is_rejected` | کلید تکراری با داده‌ی متفاوت رد می‌شود (409) |
| `Processing_the_same_delivery_several_times_creates_one_notification` | پردازش تکراری و هم‌زمانِ یک کار فقط یک اعلان می‌سازد |
| `Registered_activity_is_delivered_by_the_worker` | مسیر کامل از ثبت تا ساخت اعلان |
| `Two_workers_never_claim_the_same_delivery` | دو Worker موازی هیچ کاری را دو بار برنمی‌دارند |
| `A_failing_delivery_is_retried_and_then_marked_failed` | کار ناموفق ۵ بار تلاش می‌شود و بعد `Failed` می‌شود، بدون اثر روی کانال دیگر |
| `Running_the_backfill_again_changes_nothing_and_verify_passes` | اجرای دوباره‌ی Backfill، حتی از ردیف اول، ردیف تکراری نمی‌سازد |
| `Backfill_resumes_after_interruption` | بعد از قطع شدن، Backfill از Checkpoint ادامه می‌دهد |
| `Backfill_and_new_registrations_at_the_same_time_do_not_conflict` | Backfill و ثبت‌های جدید هم‌زمان با هم تداخل ندارند |

## ساختار پروژه

| مسیر | مسئولیت |
|---|---|
| `src/Crm.Api` | endpoint ثبت Activity (`Activities/ActivityService.cs`) |
| `src/Crm.Worker` | برداشتن کارها از دیتابیس و تلاش دوباره (`DeliveryWorker`)، ساخت اعلان (`NotificationHandler`) و ارسال Webhook (`WebhookHandler`) |
| `src/Crm.Migrator` | دستورهای جدول بالا |
| `src/Crm.Shared` | تشخیص خطای یکتایی SQL Server |
| `db/migrations` | اسکریپت‌های مرحله‌ی Expand؛ همه دوباره‌اجراشدنی هستند |
| `db/contract` | حذف ستون‌های قدیمی؛ خودکار اجرا نمی‌شود |
| `tests/Crm.Tests` | تست‌های یکپارچه روی SQL Server واقعی |

دسترسی به داده با Dapper و SQL صریح است، نه EF Core. بخش مهم این تسک رفتار دقیق SQL است (`UPDLOCK, READPAST`، ایندکس فیلترشده، به‌روزرسانی شرطی، Backfill دسته‌ای) و با SQL صریح، همان چیزی که در کد می‌بینید اجرا می‌شود.

## قرارداد API

`POST /api/activities` با هدر `X-Tenant-Id` و بدنه‌ی `{ contactId, title, requestKey }`

| پاسخ | معنی |
|---|---|
| `201 Created` | Activity جدید ساخته شد |
| `200 OK` | این `requestKey` قبلاً با همین داده ثبت شده؛ همان Activity قبلی برگردانده می‌شود |
| `409 Conflict` | این `requestKey` قبلاً با داده‌ی دیگری ثبت شده |
| `404 Not Found` | مخاطب در این Tenant وجود ندارد |
| `400 Bad Request` | `requestKey` یا `title` خالی یا بیش از حد طولانی است |

## فرض‌ها

۱. `Id` جدول‌ها از نوع `BIGINT IDENTITY` است. اسکریپت `001_legacy_schema.sql` جدول‌های فعلی را فقط روی دیتابیس خالی می‌سازد و روی دیتابیس واقعی کاری نمی‌کند.

۲. احراز هویت خارج از محدوده‌ی تسک است و Tenant از هدر `X-Tenant-Id` خوانده می‌شود. در سیستم واقعی Tenant باید از توکن کاربر بیاید.

۳. `requestKey` را کلاینت می‌سازد (مثلاً یک GUID برای هر تلاش کاربر) و در تلاش‌های دوباره همان را می‌فرستد. نسخه‌ی قدیمی کلیدی نمی‌فرستد و برای همین ستون nullable است.

۴. **رکوردهای قدیمی که Webhook یا اعلانشان هیچ‌وقت انجام نشده، دوباره ارسال نمی‌شوند.** Backfill آن‌ها را `LegacySkipped` علامت می‌زند. فرستادن Webhook برای رویدادی که ماه‌ها پیش رخ داده ممکن است در سیستم گیرنده اثر ناخواسته بگذارد. اگر کسب‌وکار ارسال دوباره را بخواهد، باید برای بازه‌ی مشخصی و آگاهانه انجام شود.

۵. یک آدرس Webhook برای همه‌ی Tenantها در تنظیمات Worker است. در سیستم واقعی هر Tenant آدرس خودش را دارد.

۶. نام Default Constraintها در اسکریپت Contract همان نام‌های اسکریپت `001` است. پیش از اجرا روی دیتابیس واقعی باید نام واقعی آن‌ها از `sys.default_constraints` بررسی شود.

## محدودیت‌ها

- **Webhook دقیقاً یک بار ارسال نمی‌شود، حداقل یک بار ارسال می‌شود.** اگر ارسال موفق شود و Worker پیش از ثبت نتیجه از کار بیفتد، Webhook دوباره فرستاده می‌شود. هر درخواست هدر `Idempotency-Key` (به شکل `activity-{id}`) دارد تا گیرنده تکراری‌ها را کنار بگذارد. با یک سیستم خارجی تضمین بیشتر از این ممکن نیست.
- Worker هر کار را برای ۵ دقیقه «اجاره» می‌کند. اگر Worker وسط کار از کار بیفتد، آن کار بعد از ۵ دقیقه دوباره برداشته می‌شود. این مدت باید از بیشترین زمان پردازش یک دسته (۲۰ کار با Timeout ده‌ثانیه‌ای) بیشتر باشد.
- ترتیب پردازش کارها تضمین نمی‌شود، چون کار ناموفق با تأخیر دوباره امتحان می‌شود. برای اعلان و Webhook این مشکلی ایجاد نمی‌کند. `LastActivityAt` در خود تراکنش ثبت به‌روز می‌شود و به ترتیب پردازش وابسته نیست.
- Worker هر ۲ ثانیه دیتابیس را جست‌وجو می‌کند. با ایندکس فیلترشده‌ی `IX_crmActivityDelivery_Pending` این کار ارزان است، ولی در حجم خیلی بالا یا وقتی سرویس‌های دیگری هم به این رویدادها نیاز پیدا کنند، باید یک Message Broker اضافه شود (ARCHITECTURE، بخش ۲).
- کوئری‌های `verify` کل جدول را می‌خوانند و روی جدول بزرگ باید در ساعت کم‌بار اجرا شوند.

## سناریوهایی که دستی اجرا و بررسی شدند

روی یک ماشین ۴ هسته‌ای با SQL Server 2022 در Docker:

| سناریو | نتیجه |
|---|---|
| Backfill روی ۱٬۰۰۰٬۰۰۰ ردیف هم‌زمان با ۳۰۰ درخواست API | Backfill در ۸۰ ثانیه تمام شد. تأخیر API در همین مدت: p50 حدود ۸ میلی‌ثانیه و p99 حدود ۶۸ میلی‌ثانیه. `verify` عدد صفر برگرداند. Worker هر ۳۰۰ اعلان و Webhook را انجام داد |
| ارسال دوباره‌ی یک درخواست / همان کلید با داده‌ی دیگر / Tenant دیگر | به ترتیب 200 با همان شناسه، 409 و 404 |
| توقف Worker و ارسال ۲۰ درخواست | API همچنان 201 داد و ۴۰ کار در وضعیت `Pending` ماندند. بعد از روشن شدن Worker همه انجام شدند |
| گیرنده‌ی Webhook از کار افتاده | کار ۵ بار تلاش شد و `Failed` شد. اعلانِ همان Activity مستقل و موفق ساخته شد. بعد از برگشتن گیرنده، `retry-failed` آن را دوباره به صف برگرداند و ارسال موفق شد |
