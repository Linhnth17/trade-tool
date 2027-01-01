using System.Globalization;
using System.Text;
using BtcSignalBot;

Console.OutputEncoding = Encoding.UTF8;

// Cách chạy: dotnet run -- [INTERVAL] [tùy chọn]            ví dụ: dotnet run -- 1h --coins BTC,ETH,SOL
//            dotnet run -- [SYMBOL] [INTERVAL] [tùy chọn]   ví dụ: dotnet run -- BTCUSDT.P 15m   (một coin)
//   --coins BTC,ETH,…    : các coin theo dõi cùng lúc (mặc định 10 coin lớn trên OKX Futures)
//   --exchange okx|binance : nguồn dữ liệu (mặc định okx)
//   --preset scalp|swing|momentum|trend : bộ tham số (mặc định: nến ≤ 5m → scalp, 1h-2h → momentum, ≥ 4h → trend, còn lại → swing)
//   --set "EntryMode=Hybrid,AdxMin=18" : chỉnh nhanh tham số chiến lược mà không sửa code
//   mặc định       : chart real-time trong console (coin đầu tiên, hoặc --focus ETH)
//   --headless     : không vẽ chart console, chỉ in log (tự bật khi output bị chuyển hướng, vd. chạy trong Docker)
//   --port 5001    : mở web dashboard tại http://localhost:5001
//                    (có biến môi trường PORT, ví dụ trên Render, thì nghe trên mọi địa chỉ ở cổng đó)
//   --continuous   : giao dịch giả lập chạy liên tục, mọi lệnh mọi coin ghi vào MỘT file Excel; khởi động lại thì nạp tiếp
//   --session 6h   : giao dịch giả lập có thời hạn; hết giờ tự tổng kết + xuất Excel
//   --replay       : đi kèm --session: mô phỏng ngay trên dữ liệu 6 giờ gần nhất thay vì chờ real-time
//   --capital 1000 --stake 1% --leverage 1 : vốn, tiền ký quỹ mỗi lệnh (1% = theo vốn hiện tại, 10 = cố định 10$),
//                    đòn bẩy (tự giảm theo mức tối đa sàn và để giá thanh lý xa hơn SL)
//   --max-drawdown 25% : vốn đã chốt sụt quá mức này so với đỉnh thì ngừng mở lệnh mới (mặc định 25%, 0 = tắt)
//   --research     : so sánh các chiến lược trên nhiều coin × khung giờ (--intervals 15m,30m,1h --modes … --candles 5000)
//   --diag         : điều kiện nào chặn lệnh nhiều nhất (theo từng coin)
var options = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
var positional = new List<string>();
for (int i = 0; i < args.Length; i++)
{
    if (!args[i].StartsWith("--")) { positional.Add(args[i]); continue; }
    bool hasValue = i + 1 < args.Length && !args[i + 1].StartsWith("--");
    options[args[i][2..]] = hasValue ? args[++i] : null;
}
double NumOpt(string name, double fallback) =>
    options.TryGetValue(name, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)
        ? d : fallback;
string[] ListOpt(string key, string[] fallback) =>
    options.GetValueOrDefault(key) is { } v ? v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : fallback;

bool replay = options.ContainsKey("replay");
bool continuous = options.ContainsKey("continuous") && !replay;
bool headless = options.ContainsKey("headless") || Console.IsOutputRedirected;
string? envPort = Environment.GetEnvironmentVariable("PORT");
TimeSpan? sessionLength = options.TryGetValue("session", out var sl) ? ParseInterval(sl ?? "6h") : null;
double capital = NumOpt("capital", 1000), leverage = NumOpt("leverage", 1);
string stakeText = options.GetValueOrDefault("stake") ?? "1%";
double stakePct = stakeText.EndsWith('%') ? ParsePercent(stakeText, "stake") : 0;
double stake = stakePct > 0 ? capital * stakePct : NumOpt("stake", 10);
double maxDrawdown = ParsePercent(options.GetValueOrDefault("max-drawdown") ?? "25%", "max-drawdown");

// "25%" → 0.25, "0" → 0. Sai định dạng thì dừng hẳn: đây là tham số rủi ro, không đoán thay người dùng
static double ParsePercent(string text, string name)
{
    if (double.TryParse(text.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
        && v is >= 0 and <= 100 && (text.EndsWith('%') || v == 0)) return v / 100;
    Console.WriteLine($"--{name} không hợp lệ: \"{text}\". Ví dụ đúng: --{name} 1%");
    Environment.Exit(2);
    return 0;
}

// Tham số vị trí: "1h" (khung giờ) hoặc "BTCUSDT.P 15m" (một coin + khung giờ) như bản cũ.
// Hậu tố ".P" như TradingView = hợp đồng vĩnh cửu (Futures); symbol không có .P là Spot.
string? symbolArg = positional.FirstOrDefault(p => p.ToUpperInvariant().EndsWith("USDT") || p.ToUpperInvariant().EndsWith("USDT.P"));
string interval = positional.FirstOrDefault(p => p != symbolArg) ?? "1h";
bool futures = symbolArg is null || symbolArg.ToUpperInvariant().EndsWith(".P");
string[] coins = symbolArg is not null
    ? [symbolArg.ToUpperInvariant().Replace(".P", "")[..^"USDT".Length]]
    : ListOpt("coins", Research.Top10).Select(c => c.ToUpperInvariant()).ToArray();
var period = ParseInterval(interval);

// --exchange okx|binance (mặc định OKX: Binance chặn nhiều máy chủ cloud)
string exchange = options.TryGetValue("exchange", out var ex0) && ex0 is not null ? ex0.ToLowerInvariant() : "okx";
using IMarketData client = exchange == "binance" ? new BinanceClient(futures) : new OkxClient(futures);
string market = client.Market;
int historyCandles = (int)NumOpt("history", 1500); // EMA200 cần ~600 nến để "ấm"; 1500 nến 1h ≈ 2 tháng
int maxCandles = Math.Max(historyCandles, 2000);

// --preset scalp|swing|momentum|trend; mặc định: nến ≤ 5m → scalp, 1h-2h → momentum, ≥ 4h → trend, còn lại → swing
double feePct = futures ? 0.0005 : 0.001; // phí taker Futures 0.05%
string preset = options.TryGetValue("preset", out var pr) && pr is not null
    ? pr.ToLowerInvariant()
    : period <= TimeSpan.FromMinutes(5) ? "scalp" : period >= TimeSpan.FromHours(4) ? "trend"
    : period >= TimeSpan.FromHours(1) ? "momentum" : "swing";
StrategySettings NewSettings()
{
    var s = preset switch
    {
        "scalp" => StrategySettings.Scalp(feePct),
        "trend" => StrategySettings.Trend(feePct),
        "momentum" => StrategySettings.Momentum(feePct),
        _ => StrategySettings.Swing(feePct),
    };
    ApplyOverrides(s, options.GetValueOrDefault("set"));
    return s;
}
var settings = NewSettings();
if (settings.UsesTrendScore) // cần 90 ngày để có điểm xu hướng + thời gian để dựng lại lệnh đang chạy
{
    historyCandles = Math.Max(historyCandles, (int)Math.Ceiling((settings.EntryMode == EntryModes.Trend ? 150 : 110) / period.TotalDays));
    maxCandles = Math.Max(maxCandles, historyCandles + 500);
}

static void ApplyOverrides(StrategySettings target, string? pairs)
{
    foreach (var pair in (pairs ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
    {
        var kv = pair.Split('=', 2);
        var prop = typeof(StrategySettings).GetProperty(kv[0].Trim());
        if (prop is null || kv.Length < 2) { Console.WriteLine($"Bỏ qua tham số không hợp lệ: {pair}"); continue; }
        prop.SetValue(target, Convert.ChangeType(kv[1].Trim(), prop.PropertyType, CultureInfo.InvariantCulture));
    }
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
// Docker/Render dừng app bằng SIGTERM: xử lý như Ctrl+C để kịp tổng kết + lưu Excel
using var sigterm = System.Runtime.InteropServices.PosixSignalRegistration.Create(
    System.Runtime.InteropServices.PosixSignal.SIGTERM, ctx => { ctx.Cancel = true; cts.Cancel(); });

// ── --research: so sánh chiến lược trên nhiều coin × khung giờ rồi thoát ──
if (options.ContainsKey("research"))
{
    await Research.RunAsync(client, coins, ListOpt("intervals", ["15m", "30m", "1h"]), ListOpt("modes", EntryModes.All),
        (int)NumOpt("candles", 5000),
        mode =>
        {
            // Cùng một bộ tham số Swing cho mọi chế độ; R:R tối thiểu 1.0 để MeanRev (chốt ở đường giữa) không bị loại oan
            var s = StrategySettings.Swing(feePct);
            ApplyOverrides(s, $"EntryMode={mode},MinRR=1.0");
            ApplyOverrides(s, options.GetValueOrDefault("set"));
            return s;
        }, cts.Token);
    return;
}

// ── --diag: điều kiện nào chặn lệnh nhiều nhất ──
if (options.ContainsKey("diag"))
{
    foreach (var coin in coins)
    {
        var candles = await Research.LoadAsync(client, coin + "USDT", interval, (int)NumOpt("candles", 5000), cts.Token);
        var ds = new IndicatorSeries(candles, settings);
        var probe = new MacdTrendStrategy(settings);
        var fails = new Dictionary<string, int>();
        int signals = 0, passed = 0, sideway = 0, ready = 0;
        for (int i = 0; i < ds.Count; i++)
        {
            var x = ds.At(i);
            if (!x.IsReady) continue;
            ready++;
            if (MacdTrendStrategy.IsSideway(x, settings)) sideway++;
            foreach (var side in new[] { Side.Long, Side.Short })
            {
                if (MacdTrendStrategy.Trigger(side, x, settings) is null) continue; // chỉ xét nến có điểm vào đúng chiều
                signals++;
                var conds = probe.Conditions(side, x);
                if (conds.All(c => c.Ok)) passed++;
                foreach (var c in conds.Where(c => !c.Ok))
                {
                    string key = c.Name.Replace("<", "").Replace(">", "").Trim();
                    fails[key] = fails.GetValueOrDefault(key) + 1;
                }
            }
        }
        Console.WriteLine($"{coin}: sideway {(double)sideway / Math.Max(ready, 1):P0} số nến, {settings.EntryMode}: " +
                          $"có điểm vào {signals}, đủ điều kiện {passed}");
        foreach (var (k, v) in fails.OrderByDescending(kv => kv.Value).Take(5))
            Console.WriteLine($"  {v,5} ({(double)v / Math.Max(signals, 1),4:P0})  {k}");
    }
    return;
}

// Nến ≤ 5m mặc định dùng Scalp, mà Scalp lỗ sạch trong backtest 2024-2026 (phí lớn hơn lãi) → phải chọn rõ mới chạy
if (settings.Name == "Scalp" && !options.ContainsKey("preset"))
{
    Console.WriteLine($"Không chạy nến {interval}: chiến lược Scalp mất hết vốn trong backtest 2024-2026 vì phí lớn hơn lãi mỗi lệnh.");
    Console.WriteLine("Nên dùng nến 1h (Momentum). Vẫn muốn thử trên tài khoản giả lập: thêm --preset scalp");
    Environment.ExitCode = 2;
    return;
}

Console.WriteLine($"{coins.Length} coin {interval} · {market} · {settings.Name}/{settings.EntryMode} · phí {settings.FeePct:0.00#%}/chiều");
var books = coins.Select(c => new CoinBook(c, NewSettings(), maxCandles)).ToList();
string label = coins.Length == 1 ? books[0].Display : $"{coins.Length} coin";
string fileTag = coins.Length == 1 ? books[0].Display : $"{client.Market.Split(' ')[0]}_{coins.Length}coin";

// ── --replay: mô phỏng phiên trên dữ liệu gần nhất cho mọi coin, rồi thoát ──
if (replay && sessionLength is { } replayLength)
{
    var now = DateTimeOffset.UtcNow;
    var end = new DateTimeOffset(now.Ticks - now.Ticks % period.Ticks, TimeSpan.Zero); // mốc đóng nến gần nhất
    var replaySession = new PaperSession(
        new PaperAccount(capital, stake, leverage, settings.FeePct, end - replayLength, end, stakePct, maxDrawdown),
        Path.Combine("reports", $"{fileTag}_{interval}_{(end - replayLength).ToLocalTime():yyyyMMdd_HHmm}_replay.xlsx"),
        label, market, interval, settings);
    var replayEngine = new Engine(client, books, interval, period, settings, replaySession, null, true, null, historyCandles);
    await replayEngine.LoadAllAsync(cts.Token, book => (candle, x, signals) =>
    {
        var closeTime = candle.OpenTime + period;
        replaySession.Prices[book.Coin] = candle.Close;
        replaySession.Account.OnCandle(book.Coin, candle, closeTime);
        foreach (var sig in signals) replaySession.Account.OnSignal(book.Coin, sig, closeTime, book.MaxLeverage);
    });
    replaySession.Account.Finish(end, replaySession.PriceOf);
    replaySession.Save(end);
    replaySession.PrintSummary(end);
    return;
}

// ── Chạy real-time ──
WebDashboard? dashboard = null;
if (envPort is not null || options.ContainsKey("port"))
{
    int port = envPort is not null ? int.Parse(envPort) : (int)NumOpt("port", 5001);
    dashboard = new WebDashboard(port, stake, leverage, settings.FeePct, publicBinding: envPort is not null);
    dashboard.Start(cts.Token);
    Console.WriteLine($"Web dashboard: {dashboard.Url}");
}
using var _dashboard = dashboard;

var now0 = DateTimeOffset.UtcNow;
PaperSession? session =
    continuous ? ContinuousSession() :
    sessionLength is { } len ? NewSession(now0, now0 + len) :
    null;

PaperSession NewSession(DateTimeOffset start, DateTimeOffset end) => new(
    new PaperAccount(capital, stake, leverage, settings.FeePct, start, end, stakePct, maxDrawdown),
    Path.Combine("reports", $"{fileTag}_{interval}_{start.ToLocalTime():yyyyMMdd_HHmm}.xlsx"),
    label, market, interval, settings);

// Chạy liên tục: một file duy nhất; có sẵn thì nạp lại toàn bộ lệnh cũ và chạy tiếp
PaperSession ContinuousSession()
{
    // Momentum ghi file riêng để không nối vào lịch sử của chiến lược 1h cũ
    string tag = settings.EntryMode == EntryModes.Momentum ? "_momentum" : "";
    string path = Path.Combine("reports", $"{fileTag}_{interval}{tag}_all.xlsx");
    var start = now0;
    List<PaperTrade> trades = [];
    if (File.Exists(path))
    {
        try
        {
            (start, trades) = ExcelReport.Load(path, coins[0], leverage);
            Console.WriteLine($"Nạp lại {trades.Count} lệnh từ {path} (chạy từ {start.ToLocalTime():dd/MM/yyyy HH:mm})");
        }
        catch (Exception ex)
        {
            // Không đọc được: cất file cũ sang tên khác chứ không ghi đè mất dữ liệu
            string backup = Path.ChangeExtension(path, $".hong-{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
            File.Move(path, backup);
            Console.WriteLine($"Không đọc được {path} ({ex.Message}). Đã đổi tên thành {backup}, bắt đầu file mới.");
        }
    }
    var s = new PaperSession(
        new PaperAccount(capital, stake, leverage, settings.FeePct, start, DateTimeOffset.MaxValue, stakePct, maxDrawdown),
        path, label, market, interval, settings);
    s.Account.Trades.AddRange(trades);
    return s;
}

var engine = new Engine(client, books, interval, period, settings, session, dashboard, headless,
    options.GetValueOrDefault("focus")?.ToUpperInvariant(), historyCandles);

// Tải lịch sử (thử lại nếu sàn lỗi), rồi chạy real-time
while (!cts.IsCancellationRequested)
{
    try
    {
        await engine.LoadAllAsync(cts.Token);
        break;
    }
    catch (OperationCanceledException) when (cts.IsCancellationRequested) { break; }
    catch (Exception ex)
    {
        Console.WriteLine($"Lỗi tải dữ liệu: {ex.Message}. Thử lại sau 10 giây...");
        dashboard?.SetStatus($"Lỗi tải dữ liệu {market}: {ex.Message} (thử lại sau 10 giây)", error: true);
        try { await Task.Delay(TimeSpan.FromSeconds(10), cts.Token); } catch (OperationCanceledException) { break; }
    }
}

if (!cts.IsCancellationRequested)
{
    dashboard?.Attach(engine, books, session, settings, interval);
    if (session is not null) foreach (var b in books) session.Prices[b.Coin] = b.Quote.Price;
    await engine.RunAsync(cts.Token);
}

// Dừng app (Ctrl+C / server tắt) hoặc phiên có hạn đã hết giờ
if (session is not null && session.HasPrices)
{
    var acc = session.Account;
    var now = DateTimeOffset.UtcNow;
    if (acc.Continuous)
    {
        // Chạy liên tục: KHÔNG đóng lệnh đang mở — lưu nguyên trạng để lần chạy sau nạp lại và chạy tiếp
        session.Save(now);
        session.PrintSummary(now);
    }
    else
    {
        var lastExit = acc.Snapshot().Select(t => t.ExitTime).Where(t => t is not null).DefaultIfEmpty(acc.End).Max() ?? acc.End;
        var end = acc.OpenTrades.Count > 0 || now < acc.End ? now : (lastExit > acc.End ? lastExit : acc.End);
        acc.Finish(end, session.PriceOf);
        session.Save(end);
        session.PrintSummary(end);
    }
}

Console.WriteLine("Đã dừng.");

static TimeSpan ParseInterval(string s)
{
    if (s.Length < 2 || !int.TryParse(s[..^1], out int n)) return TimeSpan.FromMinutes(15);
    return s[^1] switch
    {
        'm' => TimeSpan.FromMinutes(n),
        'h' => TimeSpan.FromHours(n),
        'd' => TimeSpan.FromDays(n),
        'w' => TimeSpan.FromDays(7 * n),
        _ => TimeSpan.FromMinutes(15),
    };
}
