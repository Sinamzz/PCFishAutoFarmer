using System.Windows.Forms;

namespace PCFishAutoFarmer;

public static class L
{
    public static string Current { get; private set; } = "en";
    public static bool IsFa => Current == "fa";

    public static void SetLanguage(string? language)
    {
        Current = string.Equals(language, "fa", StringComparison.OrdinalIgnoreCase) ? "fa" : "en";
    }

    public static string T(string? en)
    {
        if (string.IsNullOrEmpty(en)) return "";
        if (!IsFa) return en;
        return Fa.TryGetValue(en, out var fa) ? fa : en;
    }

    public static string F(string enFormat, params object[] args)
    {
        return string.Format(T(enFormat), args);
    }

    public static string Multi(string? text)
    {
        if (string.IsNullOrEmpty(text) || !IsFa) return text ?? "";
        var parts = text.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < parts.Length; i++)
        {
            var line = parts[i];
            if (line.Length == 0) continue;
            var translated = T(line);
            if (translated == line && line.Length > 2 && (line.StartsWith("• ") || line.StartsWith("- ")))
                translated = line[..2] + T(line[2..]);
            parts[i] = translated;
        }
        return string.Join("\r\n", parts);
    }

    public static void LocalizeTree(Control root)
    {
        if (!IsFa || root == null) return;
        TranslateControl(root);
    }

    private static void TranslateControl(Control c)
    {
        try
        {
            if (c is TextBoxBase || c is NumericUpDown || c is ComboBox || c is DataGridView) { }
            else if (!string.IsNullOrEmpty(c.Text))
            {
                string tr = Multi(c.Text);
                if (tr != c.Text) c.Text = tr;
            }

            if (c is DataGridView grid)
            {
                foreach (DataGridViewColumn col in grid.Columns)
                {
                    if (!string.IsNullOrEmpty(col.HeaderText))
                    {
                        string tr = T(col.HeaderText);
                        if (tr != col.HeaderText) col.HeaderText = tr;
                    }
                }
            }
            else if (c is ComboBox cb)
            {
                for (int i = 0; i < cb.Items.Count; i++)
                {
                    string? item = cb.Items[i]?.ToString();
                    if (item == null) continue;
                    string tr = T(item);
                    if (tr != item) cb.Items[i] = tr;
                }
            }
            else if (c is TextBox tb && !string.IsNullOrEmpty(tb.PlaceholderText))
            {
                tb.PlaceholderText = T(tb.PlaceholderText);
            }

            foreach (Control child in c.Controls) TranslateControl(child);
        }
        catch { }
    }

    private static readonly Dictionary<string, string> Fa = new(StringComparer.Ordinal)
    {
        ["Connection failed"] = "خطا در اتصال",
        ["Connection restored"] = "اتصال برقرار شد",
        ["Connection to Frida and the game was restored. Auto continues."] = "اتصال به Frida و بازی دوباره برقرار شد. اجرای خودکار ادامه دارد.",
        ["Tried {0} times to restart the game and reconnect to Frida, but it did not work. Auto stopped."] = "{0} بار بازی را ریستارت کردم و دوباره به Frida وصل شدم، ولی نشد. اجرای خودکار متوقف شد.",

        ["Start Auto"] = "شروع خودکار",
        ["Stop"] = "توقف",
        ["Skip Wait && Run"] = "رد کردن انتظار و اجرا",
        ["Skip Wait & Run"] = "رد کردن انتظار و اجرا",
        ["Fetch Steam Prices"] = "دریافت قیمت‌های Steam",
        ["Dismiss"] = "بستن",
        ["Fetching..."] = "در حال دریافت...",

        ["Dashboard"] = "داشبورد",
        ["Inventory"] = "موجودی",
        ["Restricted Inventory"] = "موجودی Restricted",
        ["Seasonal Watchlist"] = "واچ‌لیست فصلی",
        ["Steam Market Prices"] = "قیمت‌های بازار Steam",
        ["Logs (English)"] = "لاگ‌ها (English)",
        ["Settings"] = "تنظیمات",

        ["Automation Status"] = "وضعیت اجرای خودکار",
        ["Scheduler / Status:"] = "زمان‌بند / وضعیت:",
        ["Current phase:"] = "فاز فعلی:",
        ["Connection:"] = "اتصال:",
        ["Cycle:"] = "سایکل:",
        ["Next run:"] = "اجرای بعدی:",
        ["Hearts (breed charge):"] = "قلب‌ها (شارژ Breed):",
        ["Inventory summary:"] = "خلاصهٔ موجودی:",
        ["Restricted inventory:"] = "موجودی Restricted:",
        ["Steam prices:"] = "قیمت‌های Steam:",
        ["Last completed cycle:"] = "آخرین سایکل:",
        ["Safety mode:"] = "حالت ایمنی:",
        ["Rules:"] = "قوانین:",
        ["Breed only same-tier + same-star pairs, highest tier and stars first; continues until hearts run out."] = "Breed فقط بین جفت‌های هم‌Tier و هم‌ستاره، اولویت با Tier و ستارهٔ بالاتر؛ تا تمام شدن قلب‌ها ادامه می‌دهد.",
        ["Merge only groups of 10 same-tier + same-star fish where every fish has BreedCount = 0."] = "Merge فقط گروه‌های ۱۰تایی هم‌Tier و هم‌ستاره که همهٔ ماهی‌ها BreedCount = 0 دارند.",
        ["Restricted fish (factors enabled in Settings: Legendary, Mythic, 5★, seasonal, recipe seasons, price lock) are never touched; disabling price lock needs confirmation."] = "ماهی‌های Restricted (عوامل فعال در Settings: Legendary، Mythic، 5★، فصلی، فصل‌های رسپی، Price lock) هرگز دست‌کاری نمی‌شوند؛ خاموش کردن Price lock کانفیرم می‌خواهد.",
        ["Every action and offspring is logged in English (text log + JSONL history)."] = "هر اکشن و فرزند به انگلیسی لاگ می‌شود (text log + JSONL history).",

        ["Search:"] = "جست‌وجو:",
        ["name / type / id / tier"] = "نام / type / id / Tier",
        ["All fish"] = "همهٔ ماهی‌ها",
        ["Eligible for Breed"] = "واجد شرایط Breed",
        ["Eligible for Merge"] = "واجد شرایط Merge",
        ["Restricted (do not touch)"] = "Restricted (دست نزن)",
        ["Has BreedCount > 0"] = "BreedCount > 0",
        ["Exhausted (BreedCount = 0)"] = "تمام‌شده (BreedCount = 0)",
        ["Cooldown / unavailable"] = "کول‌داون / در دسترس نیست",
        ["Type"] = "Type",
        ["Species"] = "گونه",
        ["Tier"] = "Tier",
        ["Stars"] = "ستاره",
        ["Breed (bc/bm)"] = "Breed (bc/bm)",
        ["Status"] = "وضعیت",
        ["Market (USD)"] = "بازار (USD)",
        ["Protection / Reason"] = "محافظت / دلیل",
        ["Cooldown (nx)"] = "کول‌داون (nx)",
        ["Protection"] = "محافظت",
        ["Restriction Reason(s)"] = "دلیل(های) Restricted",
        ["Select a fish to see full details."] = "یک ماهی انتخاب کن تا جزئیات کامل را ببینی.",

        ["READ-ONLY SAFE LIST — automation will NEVER breed, merge, or export these fish."] = "لیست امن فقط‌خواندنی — اجرای خودکار هرگز این ماهی‌ها را Breed، Merge یا Export نمی‌کند.",
        ["Protected by the restriction factors enabled in Settings (defaults: Legendary, Mythic, 5★, seasonal fish, Season 3 recipe fish, price-locked fish above $1.00)."] = "بر اساس عوامل Restricted فعال در Settings (پیش‌فرض: Legendary، Mythic، 5★، ماهی فصلی، ماهی رسپی Season 3، ماهی Price-locked بالای $1.00).",

        ["Seasonal fish and recipe ingredients/targets from the game data (Seasons 1, 2, and 3)."] = "ماهی‌های فصلی و مواد/هدف‌های رسپی از دادهٔ بازی (فصل‌های ۱، ۲ و ۳).",
        ["Seasonal fish protection and per-season recipe fish protection can be toggled in Settings (defaults: Seasonal on, Season 3 recipe on)."] = "محافظت ماهی‌های فصلی و ماهی‌های رسپی هر فصل در Settings قابل تغییر است (پیش‌فرض: فصلی روشن، رسپی Season 3 روشن).",
        ["Code"] = "کد",
        ["Name"] = "نام",
        ["Season"] = "فصل",
        ["Role"] = "نقش",
        ["Purpose"] = "دلیل محافظت",
        ["Protected Because"] = "دلیل محافظت",

        ["Fetch Steam Prices (USD)"] = "دریافت قیمت‌های Steam (USD)",
        ["Fetching Steam prices..."] = "در حال دریافت قیمت‌های Steam...",
        ["Lowest Price (USD)"] = "کمترین قیمت (USD)",
        ["Price Locked?"] = "Price Lock شده؟",
        ["Steam Price Text"] = "متن قیمت Steam",
        ["Market Hash Name"] = "Market Hash Name",

        ["hours"] = "ساعت",
        ["All History"] = "همهٔ تاریخچه",
        ["Open Log Folder"] = "باز کردن پوشهٔ لاگ",
        ["Open Log File"] = "باز کردن فایل لاگ",
        ["Clear View"] = "پاک کردن نمایش",
        ["Last {0}h History"] = "تاریخچهٔ {0} ساعت اخیر",

        ["Connection & Game Launch"] = "اتصال و اجرای بازی",
        ["Language / زبان:"] = "زبان / Language:",
        ["Browse..."] = "انتخاب...",
        ["PCFishFrida.exe path:"] = "مسیر PCFishFrida.exe:",
        ["PCFish.exe path (optional):"] = "مسیر PCFish.exe (اختیاری):",
        ["Frida worker TCP port:"] = "پورت TCP ورکر Frida:",
        ["Steam App ID:"] = "Steam App ID:",
        ["Launch PC Fish through Steam if not running (waits for 60s Frida grace)"] = "اگر بازی باز نیست از Steam اجرا کن (انتظار ۶۰ ثانیه grace برای Frida)",
        ["Close PC Fish after each cycle"] = "بعد از هر سایکل PC Fish را ببند",
        ["Fetch Steam prices on startup (one session) and refresh price locks"] = "در شروع برنامه قیمت‌های Steam را بگیر (یک نشست) و Price lockها را بروز کن",
        ["Restriction Factors — choose what becomes Restricted (never touched)"] = "عوامل Restricted — انتخاب کن چه چیزهایی Restricted شوند (دست نخورند)",
        ["5★ fish (grade 5)"] = "ماهی 5★ (grade 5)",
        ["Seasonal fish (Season > 0)"] = "ماهی فصلی (Season > 0)",
        ["S1 recipe fish"] = "ماهی رسپی S1",
        ["S2 recipe fish"] = "ماهی رسپی S2",
        ["S3 (current) recipe fish"] = "ماهی رسپی S3 (فصل فعلی)",
        ["Price-locked fish (lowest market price above the USD threshold) — turning this OFF asks for confirmation"] = "ماهی Price-locked (کمترین قیمت بازار بالای آستانهٔ USD) — خاموش کردنش کانفیرم می‌خواهد",
        ["Dry-Run (build a plan, show the Dry-Run Plan Review window each cycle, never send BREED/MERGE)"] = "Dry-Run (ساختن پلن و نمایش پنجرهٔ Dry-Run Plan Review در هر سایکل؛ هیچ BREED/MERGE فرستاده نمی‌شود)",
        ["Scheduling & Safety"] = "زمان‌بندی و ایمنی",
        ["Random delay (minutes):  min"] = "تأخیر رندوم (دقیقه):  حداقل",
        ["max"] = "حداکثر",
        ["Price lock threshold (USD):"] = "آستانهٔ Price lock (USD):",
        ["Connect retries / delay (s):"] = "تلاش مجدد اتصال / تأخیر (ثانیه):",
        ["delay"] = "تأخیر",
        ["Action retries / delay (s):"] = "تلاش مجدد اکشن / تأخیر (ثانیه):",
        ["Min seconds between actions:"] = "حداقل ثانیه بین اکشن‌ها:",
        ["Reconnect grace before game restart (s):"] = "مهلت اتصال مجدد قبل از ری‌استارت بازی (ثانیه):",
        ["max restarts"] = "حداکثر ری‌استارت",
        ["Max breeds / cycle:"] = "حداکثر Breed در هر سایکل:",
        ["max merges"] = "حداکثر Merge",
        ["Save Settings"] = "ذخیرهٔ تنظیمات",
        ["Settings saved at {0} (price threshold ${1:0.00})"] = "تنظیمات در {0} ذخیره شد (آستانهٔ قیمت ${1:0.00})",

        ["Total: {0} | Shown: {1} | Breed-eligible: {2} | Merge-eligible: {3} | Restricted: {4}"] = "کل: {0} | نمایش: {1} | واجد Breed: {2} | واجد Merge: {3} | Restricted: {4}",
        ["Total fish: {0} | Restricted: {1} | Breed-eligible: {2} | Merge-eligible: {3} | Basic: {4}"] = "کل ماهی‌ها: {0} | Restricted: {1} | واجد Breed: {2} | واجد Merge: {3} | Basic: {4}",
        ["{0} fish currently in RESTRICTED inventory (enabled factors: {1})"] = "{0} ماهی در موجودی RESTRICTED (عوامل فعال: {1})",

        ["Basic (ignored)"] = "Basic (نادیده)",
        ["Placed in tank"] = "در تانک",
        ["Locked"] = "قفل‌شده",
        ["BreedReady?"] = "آمادهٔ Breed؟",
        ["Exhausted (bc=0)"] = "تمام‌شده (bc=0)",
        ["Breed eligible"] = "واجد شرایط Breed",
        ["Cooldown"] = "کول‌داون",
        ["Merge eligible (bc=0)"] = "واجد شرایط Merge (bc=0)",
        ["cooldown"] = "کول‌داون",
        ["ready"] = "آماده",
        ["unparsed"] = "نامشخص",
        ["Selected: id={0} | {1} [{2}] | {3} ({4}) | {5}★ {6} | BreedCount={7}/{8} | Placed={9} | Locked={10} | NextBreed={11} | Market={12} | {13}"] = "انتخاب‌شده: id={0} | {1} [{2}] | {3} ({4}) | {5}★ {6} | BreedCount={7}/{8} | در تانک={9} | قفل={10} | Breed بعدی={11} | بازار={12} | {13}",

        ["Steam prices (USD): {0} quotes saved | last fetched {1} | above ${2:0.00}: {3} | price protection: {4}"] = "قیمت‌های Steam (USD): {0} قیمت ذخیره شده | آخرین دریافت {1} | بالای ${2:0.00}: {3} | محافظت قیمت: {4}",
        ["ON (restricted)"] = "روشن (Restricted)",
        ["OFF (not restricted by price)"] = "خاموش (بدون Restricted قیمتی)",
        ["Steam prices (USD): no price cache yet. Threshold: ${0:0.00}"] = "قیمت‌های Steam (USD): هنوز کش قیمتی وجود ندارد. آستانه: ${0:0.00}",
        ["Source: Steam Community Market, appid {0}, currency USD. "] = "منبع: Steam Community Market، appid {0}، ارز USD. ",
        ["Price protection is {0}: items above ${1:0.00} are treated as restricted only while it is enabled. "] = "محافظت قیمت {0} است: آیتم‌های بالای ${1:0.00} فقط تا وقتی این گزینه فعال است Restricted محسوب می‌شوند. ",
        ["Click 'Fetch Steam Prices (USD)' to fetch all market quotes in one session. "] = "برای دریافت همهٔ قیمت‌های بازار در یک نشست روی 'Fetch Steam Prices (USD)' کلیک کن. ",
        ["Fetch status: {0}"] = "وضعیت دریافت: {0}",
        ["ON"] = "روشن",
        ["OFF"] = "خاموش",

        ["Running cycle"] = "در حال اجرای سایکل",
        ["Auto running (scheduled)"] = "اجرای خودکار (زمان‌بندی‌شده)",
        ["Stopped"] = "متوقف",
        [" | price fetch running"] = " | دریافت قیمت‌ها در حال اجرا",
        ["Idle"] = "بی‌کار",
        ["Connect"] = "اتصال",
        ["Breed"] = "Breed",
        ["Merge"] = "Merge",
        ["Dry-Run Review"] = "بازبینی Dry-Run",
        ["Recovery"] = "بازیابی اتصال",
        ["Restarting game"] = "ری‌استارت بازی",
        ["Waiting"] = "در انتظار",
        ["Running"] = "در حال اجرا",
        ["Connected (worker {0}, 127.0.0.1:{1}, minInterval={2}s)"] = "متصل (worker {0}، 127.0.0.1:{1}، minInterval={2}s)",
        ["Not connected (worker port {0}; launched when cycle runs)"] = "قطع (پورت worker {0}؛ هنگام اجرای سایکل لانچ می‌شود)",
        ["#{0} | Last breeds={1}, last merges={2}"] = "#{0} | آخرین Breedها={1}، آخرین Mergeها={2}",
        ["{0:yyyy-MM-dd HH:mm:ss} (in {1:mm\\:ss}) | random interval {2}-{3} min | click 'Skip Wait & Run' to start now"] = "{0:yyyy-MM-dd HH:mm:ss} (تا {1:mm\\:ss} دیگر) | اینتروال رندوم {2}-{3} دقیقه | برای شروع فوری 'Skip Wait & Run' را بزن",
        ["Cycle running..."] = "در حال اجرای سایکل...",
        ["Not scheduled"] = "زمان‌بندی نشده",
        ["Next run: {0:HH:mm:ss} (in {1:mm\\:ss})"] = "اجرای بعدی: {0:HH:mm:ss} (تا {1:mm\\:ss} دیگر)",
        ["Next run: —"] = "اجرای بعدی: —",
        ["Next run: -"] = "اجرای بعدی: —",
        ["{0} / 5 hearts"] = "{0} / 5 قلب",
        [" (next heart ~{0}s)"] = " (قلب بعدی ~{0} ثانیه)",
        [" | price protection: {0}"] = " | محافظت قیمت: {0}",
        ["Cycle #{0}: breeds={1}, merges={2}, status={3}"] = "سایکل #{0}: Breedها={1}، Mergeها={2}، وضعیت={3}",
        ["running"] = "در حال اجرا",
        ["completed"] = "تکمیل‌شده",
        ["DRY-RUN ENABLED — plan review window opens each cycle; no real BREED/MERGE commands are sent."] = "Dry-Run فعال است — پنجرهٔ بازبینی پلن در هر سایکل باز می‌شود؛ هیچ دستور واقعی BREED/MERGE فرستاده نمی‌شود.",
        ["LIVE — real BREED/MERGE commands enabled by rules."] = "LIVE — دستورهای واقعی BREED/MERGE طبق قوانین فعال هستند.",
        ["Status: starting..."] = "وضعیت: در حال شروع...",
        ["Status: {0} | Phase: {1} | Hearts: {2}"] = "وضعیت: {0} | فاز: {1} | قلب‌ها: {2}",
        ["Prices: —"] = "قیمت‌ها: —",
        ["Prices: {0} quotes | above ${1:0.00}: {2} | priceProt: {3}"] = "قیمت‌ها: {0} مورد | بالای ${1:0.00}: {2} | PriceProt: {3}",
        ["Prices: no cache (threshold ${0:0.00}, priceProt {1})"] = "قیمت‌ها: بدون کش (آستانه ${0:0.00}، PriceProt {1})",

        ["Dry-Run Plan Review — Cycle #{0}"] = "بازبینی پلن Dry-Run — سایکل #{0}",
        ["Dry-Run Plan Review - Cycle #{0}"] = "بازبینی پلن Dry-Run — سایکل #{0}",
        ["Dry-Run is ON - nothing in this plan will be sent to the game. Review the planned actions, then approve or reject."] = "Dry-Run فعال است — هیچ‌کدام از این پلن به بازی فرستاده نمی‌شود. اکشن‌های برنامه‌ریزی‌شده را ببین و تأیید یا رد کن.",
        ["Dry-Run is ON — nothing in this plan will be sent to the game. Review the planned actions, then approve or reject."] = "Dry-Run فعال است — هیچ‌کدام از این پلن به بازی فرستاده نمی‌شود. اکشن‌های برنامه‌ریزی‌شده را ببین و تأیید یا رد کن.",
        ["YES (> ${0:0.00})"] = "بله (> ${0:0.00})",
        ["above threshold — protection OFF"] = "بالای آستانه — محافظت خاموش",
        ["no"] = "خیر",
        ["Dry-Run is ON — nothing in this plan will be sent to the game. Review the planned actions, then approve or reject."] = "Dry-Run فعال است — هیچ‌کدام از این پلن به بازی فرستاده نمی‌شود. اکشن‌های برنامه‌ریزی‌شده را ببین و تأیید یا رد کن.",
        ["DRY-RUN"] = "DRY-RUN",
        ["Fish in tank"] = "ماهی در تانک",
        ["Hearts"] = "قلب‌ها",
        ["Restricted"] = "Restricted",
        ["Breed-eligible"] = "واجد Breed",
        ["Merge-eligible"] = "واجد Merge",
        ["Planned breeds"] = "Breedهای برنامه‌ریزی‌شده",
        ["Planned merges"] = "Mergeهای برنامه‌ریزی‌شده",
        ["#"] = "#",
        ["Action"] = "اکشن",
        ["Tier / Stars"] = "Tier / ستاره",
        ["Planned Action"] = "اکشن برنامه‌ریزی‌شده",
        ["Details"] = "جزئیات",
        ["Hide"] = "بستن",
        ["Approve && Continue"] = "تأیید و ادامه",
        ["Approve & Continue"] = "تأیید و ادامه",
        ["Reject && Skip"] = "رد و رد شدن",
        ["Reject & Skip"] = "رد و رد شدن",
        ["Approve: accept this plan and continue to the next scheduled cycle."] = "تأیید: این پلن پذیرفته می‌شود و برنامه به سایکل بعدی می‌رود.",
        ["Reject: discard this plan and continue to the next scheduled cycle. Dry-Run never sends BREED or MERGE commands."] = "رد: این پلن کنار گذاشته می‌شود و برنامه به سایکل بعدی می‌رود. Dry-Run هرگز دستور BREED یا MERGE نمی‌فرستد.",
        ["Enter = Approve    ·    Esc = Reject    ·    Closing this window counts as Reject"] = "Enter = تأیید    ·    Esc = رد    ·    بستن پنجره به معنی رد است",
        ["No actions are planned for this cycle."] = "برای این سایکل هیچ اکشنی برنامه‌ریزی نشده است.",
        ["There are no legal same-tier / same-star breed pairs with hearts left and no eligible group of 10 BreedCount=0 fish to merge.\r\nThe scheduler will continue to the next cycle."] = "هیچ جفت قانونی هم‌Tier/هم‌ستاره برای Breed با قلب باقی‌مانده نیست و هیچ گروه ۱۰تایی واجد شرایط Merge با BreedCount=0 وجود ندارد.\r\nبرنامه به سایکل بعدی می‌رود.",

        ["Breed & Merge History — All History"] = "تاریخچهٔ Breed و Merge — همهٔ تاریخچه",
        ["Breed & Merge History — Last {0} Hours"] = "تاریخچهٔ Breed و Merge — {0} ساعت اخیر",
        ["first time viewed"] = "اولین بازدید",
        ["Showing breeds and merges from the last {0} hour(s)."] = "نمایش Breedها و Mergeهای {0} ساعت اخیر.",
        ["Showing every breed and merge recorded so far."] = "نمایش همهٔ Breedها و Mergeهای ثبت‌شده تا الان.",
        ["Previous view: {0} — entries shown now are marked as seen for your next visit (newest first)."] = "بازدید قبلی: {0} — موارد نمایش‌داده‌شده الان برای بازدید بعدی «دیده‌شده» علامت می‌خورند (جدیدترین اول).",
        ["Breeds: {0}   ·   Merges: {1}"] = "Breedها: {0}   ·   Mergeها: {1}",
        ["NEW: {0}   ·   Seen: {1}"] = "جدید: {0}   ·   دیده‌شده: {1}",
        ["Bold = new since your last visit   ·   dimmed = seen earlier   ·   BREED = green   ·   MERGE = purple   ·   click Details to see every fish involved"] = "بولد = جدید از بازدید قبلی   ·   کم‌رنگ = قبلاً دیده شده   ·   BREED = سبز   ·   MERGE = بنفش   ·   برای دیدن همهٔ ماهی‌ها Details را بزن",
        ["Click a card (or its Details button) to expand the parents / offspring breakdown for BREED, or the ten merged fish and result for MERGE."] = "برای باز شدن جزئیات، روی کارت (یا دکمهٔ Details) کلیک کن: در BREED والدها و فرزند، در MERGE ده ماهی مرج‌شده و نتیجه نمایش داده می‌شود.",
        ["No breeds or merges recorded in the last 24 hours.\r\nRun a live cycle and every breed and merge will appear here with fish icons and full details."] = "در ۲۴ ساعت اخیر هیچ Breed یا Mergeای ثبت نشده.\r\nیک سایکل واقعی اجرا کن تا همهٔ Breedها و Mergeها با آیکون ماهی و جزئیات کامل اینجا بیایند.",
        ["PARENT A"] = "والد A",
        ["PARENT B"] = "والد B",
        ["OFFSPRING"] = "فرزند",
        ["RESULT FISH"] = "ماهی نتیجه",
        ["MERGED FISH ({0})"] = "ماهی‌های مرج‌شده ({0})",
        ["PARENTS & OFFSPRING"] = "والدین و فرزند",
        ["RESULT OF {0} MERGED FISH"] = "نتیجهٔ Merge {0} ماهی",
        ["Not recorded in history"] = "در تاریخچه ثبت نشده",
        ["No consumed fish recorded"] = "ماهی مصرف‌شده‌ای ثبت نشده",
        ["No result fish recorded"] = "ماهی نتیجه‌ای ثبت نشده",
        ["Merged: "] = "Merge شده: ",

        ["Cycle tasks:"] = "تسک‌های سایکل:",
        ["Breed + Merge"] = "Breed + Merge",
        ["Breed only"] = "فقط Breed",
        ["Merge only"] = "فقط Merge",
        ["None (both disabled)"] = "هیچ‌کدام (هر دو خاموش)",
        ["Tasks to run each cycle:"] = "تسک‌هایی که در هر سایکل اجرا شوند:",
        ["Breed + Merge (both)"] = "Breed + Merge (هر دو)",
        ["About"] = "درباره",
        ["GitHub: @Sinamzz"] = "گیت‌هاب: @Sinamzz",
        ["About PCFish Auto Farmer"] = "دربارهٔ PCFish Auto Farmer",
        ["Version {0}"] = "نسخه {0}",
        ["Windows desktop companion for PC FISH: Taskbar Aquarium — automated breeding and merging cycles, Steam Community Market USD price locks, seasonal watchlist and protected Restricted inventory."] = "همراه دسکتاپ ویندوزی برای PC FISH: Taskbar Aquarium — سایکل‌های خودکار Breed و Merge، قفل قیمت USD بازار Steam، واچ‌لیست فصلی و موجودی Restricted محافظت‌شده.",
        ["Developer"] = "توسعه‌دهنده",
        ["Open GitHub Profile"] = "باز کردن پروفایل گیت‌هاب",
        ["Open Repository"] = "باز کردن مخزن پروژه",
        ["Star on GitHub"] = "ستاره دادن به ریپو در گیت‌هاب",
        ["Fork on GitHub"] = "فورک کردن ریپو در گیت‌هاب",
        ["Close"] = "بستن",
        ["Unofficial community tool. Not affiliated with Steam, Valve or the PC FISH developers. All game names and trademarks belong to their owners."] = "ابزار غیررسمی و اجتماعی. وابسته به Steam، Valve یا سازندگان PC FISH نیست. همهٔ نام‌ها و علائم تجاری متعلق به صاحبانشان است.",

        ["AUTOMATION NEVER TOUCHES RESTRICTED FISH."] = "اجرای خودکار هرگز به ماهی‌های Restricted دست نمی‌زند.",
        ["Protected by the restriction factors enabled in Settings (defaults: Legendary, Mythic, 5★, seasonal fish, Season 3 recipe fish, price-locked fish above $1.00)."] = "بر اساس عوامل Restricted فعال در Settings (پیش‌فرض: Legendary، Mythic، 5★، ماهی فصلی، ماهی رسپی Season 3، ماهی Price-locked بالای $1.00).",
        ["Select a fish and click 'Un-restrict Selected' to allow that single fish, or 'Refresh Rules' to re-apply every rule and re-restrict everything."] = "یک ماهی انتخاب کن و برای آزاد کردن همان ماهی 'Un-restrict Selected' را بزن، یا برای اعمال دوبارهٔ همهٔ قوانین روی همهٔ ماهی‌ها 'Refresh Rules' را بزن.",
        ["Un-restrict Selected"] = "آزاد کردن انتخاب‌شده",
        ["Refresh Rules"] = "اعمال دوبارهٔ قوانین",
        ["Restricted: {0} fish  ·  manual un-restrict overrides: {1}"] = "Restricted: {0} ماهی  ·  آزادسازی دستی: {1}",
        ["Manually allowed"] = "آزادشدهٔ دستی",
        ["Select a restricted fish in the list first."] = "اول یک ماهی Restricted را از لیست انتخاب کن.",
        ["Un-restrict fish"] = "آزاد کردن ماهی",
        ["This fish is no longer in the current inventory snapshot."] = "این ماهی دیگر در آخرین موجودی خوانده‌شده نیست.",
        ["Un-restrict selected fish"] = "آزاد کردن ماهی انتخاب‌شده"
    };
}
