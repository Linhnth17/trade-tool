using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;

namespace BtcSignalBot;

/// <summary>
/// Web dashboard nhỏ (HttpListener) cho nhiều coin: chart nến real-time + điểm LONG/SHORT + TP/SL,
/// mọi vị thế đang mở, trạng thái tài khoản giả lập chung. Trang tự hỏi API mỗi giây.
///   GET /                       trang HTML
///   GET /api/overview           danh sách coin: giá, % thay đổi, trạng thái thị trường, vị thế (cho thanh chọn coin)
///   GET /api/state?coin=BTC     trạng thái đầy đủ của một coin (chart, điều kiện, vị thế, phiên, lệnh)
///   GET /api/status             thông báo đang tải / lỗi kết nối sàn
///   GET /report.xlsx            tải báo cáo Excel của phiên đang chạy
///   GET /reports                danh sách các báo cáo Excel đã lưu
///   GET /health                 "ok" — cho dịch vụ ping giữ app không bị ngủ (UptimeRobot...)
/// Dữ liệu một coin chỉ được tính khi có người xem (và lưu tạm 1.5 giây) để đỡ tốn CPU của server free.
/// </summary>
public sealed class WebDashboard : IDisposable
{
    private const int MaxCandles = 400;
    private const string ReportsDir = "reports";
    private static readonly TimeSpan CacheFor = TimeSpan.FromMilliseconds(1500);

    private readonly HttpListener _listener = new();
    private volatile string _statusJson = """{"status":"Đang khởi động…","error":false}""";
    private volatile bool _error;

    // Gắn sau khi engine tải xong lịch sử
    private volatile Dictionary<string, CoinBook>? _books;
    private Engine? _engine;
    private PaperSession? _session;
    private StrategySettings? _settings;
    private string _interval = "";

    // Cỡ lệnh dùng để quy đổi vị thế của chiến lược ra ký quỹ / PNL kiểu Binance khi lệnh không thuộc phiên thử
    private readonly double _stake, _leverage, _feePct;
    private readonly ConcurrentDictionary<string, (DateTime At, string Json)> _cache = new();

    /// <param name="publicBinding">true: nghe trên mọi địa chỉ (chạy trên server/Docker); false: chỉ localhost.</param>
    public WebDashboard(int port, double stake, double leverage, double feePct, bool publicBinding = false)
    {
        Port = port;
        (_stake, _leverage, _feePct) = (stake, leverage, feePct);
        _listener.Prefixes.Add(publicBinding ? $"http://*:{port}/" : $"http://localhost:{port}/");
    }

    public int Port { get; }
    public string Url => $"http://localhost:{Port}/";

    /// <summary>Bắt đầu phục vụ dữ liệu sau khi engine đã tải xong lịch sử các coin.</summary>
    public void Attach(Engine engine, IReadOnlyList<CoinBook> books, PaperSession? session, StrategySettings settings, string interval)
    {
        (_engine, _session, _settings, _interval) = (engine, session, settings, interval);
        _books = books.ToDictionary(b => b.Coin);
        _error = false;
    }

    public void Start(CancellationToken ct)
    {
        _listener.Start();
        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested && _listener.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = await _listener.GetContextAsync(); }
                catch (Exception) when (ct.IsCancellationRequested || !_listener.IsListening) { break; }
                _ = Task.Run(() => Handle(ctx));
            }
        }, ct);
    }

    private void Handle(HttpListenerContext ctx)
    {
        try
        {
            var path = ctx.Request.Url?.AbsolutePath ?? "/";
            var books = _books;
            bool ready = books is not null && !_error;
            if (path == "/api/state")
            {
                string coin = (ctx.Request.QueryString["coin"] ?? "").ToUpperInvariant();
                var book = ready ? (books!.TryGetValue(coin, out var b) ? b : books!.Values.First()) : null;
                Json(ctx, book is null ? _statusJson : Cached("state:" + book.Coin, () => State(book)) ?? _statusJson);
            }
            else if (path == "/api/overview")
                Json(ctx, ready ? Cached("overview", Overview) ?? "[]" : "[]");
            else if (path == "/api/status")
                Json(ctx, _statusJson);
            else if (path == "/health")
                Write(ctx, "text/plain; charset=utf-8", "ok"u8.ToArray());
            else if (path == "/report.xlsx" && _session?.ReportPath is { } rp && File.Exists(rp))
                SendFile(ctx, rp);
            else if (path == "/reports")
                Write(ctx, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(ReportsPage()));
            else if (path.StartsWith("/reports/") && SafeReport(Uri.UnescapeDataString(path["/reports/".Length..])) is { } file)
                SendFile(ctx, file);
            else if (path == "/")
                Write(ctx, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(DashboardPage.Html));
            else
            {
                ctx.Response.StatusCode = 404;
                ctx.Response.Close();
            }
        }
        catch (Exception)
        {
            try { ctx.Response.Abort(); } catch { /* client đã ngắt */ }
        }
    }

    private string? Cached(string key, Func<string?> build)
    {
        if (_cache.TryGetValue(key, out var c) && DateTime.UtcNow - c.At < CacheFor) return c.Json;
        var json = build();
        if (json is not null) _cache[key] = (DateTime.UtcNow, json);
        return json;
    }

    private static void Json(HttpListenerContext ctx, string json) =>
        Write(ctx, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json));

    private static void SendFile(HttpListenerContext ctx, string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var ms = new MemoryStream();
        fs.CopyTo(ms);
        ctx.Response.AddHeader("Content-Disposition", $"attachment; filename=\"{Path.GetFileName(path)}\"");
        Write(ctx, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", ms.ToArray());
    }

    /// <summary>Chỉ cho tải file .xlsx nằm đúng trong thư mục reports (chặn kiểu "../../etc/passwd").</summary>
    private static string? SafeReport(string name)
    {
        if (name != Path.GetFileName(name) || !name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) return null;
        var full = Path.Combine(ReportsDir, name);
        return File.Exists(full) ? full : null;
    }

    private static string ReportsPage()
    {
        var files = Directory.Exists(ReportsDir)
            ? new DirectoryInfo(ReportsDir).GetFiles("*.xlsx").OrderByDescending(f => f.LastWriteTimeUtc).ToList()
            : [];
        var rows = string.Concat(files.Select(f =>
            $"<tr><td><a href=\"/reports/{Uri.EscapeDataString(f.Name)}\">{WebUtility.HtmlEncode(f.Name)}</a></td>" +
            $"<td>{f.LastWriteTime:dd/MM/yyyy HH:mm}</td><td>{f.Length / 1024.0:0.#} KB</td></tr>"));
        return $$"""
            <!doctype html><html lang="vi"><head><meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1"><title>Báo cáo</title>
            <style>body{margin:0;padding:20px 16px;background:#0b0e14;color:#e6e9ef;font:14px system-ui,sans-serif}
            a{color:#38bdf8}table{border-collapse:collapse;width:100%;max-width:720px}
            td,th{padding:8px 10px;border-bottom:1px solid #222a3a;text-align:left}th{color:#8b93a7}</style></head>
            <body><p><a href="/">← Dashboard</a></p><h2>Báo cáo Excel</h2>
            <table><tr><th>File</th><th>Cập nhật</th><th>Dung lượng</th></tr>{{(rows.Length > 0 ? rows : "<tr><td colspan=3>Chưa có báo cáo.</td></tr>")}}</table>
            <p style="color:#8b93a7">Lưu ý: gói free không có ổ đĩa lâu dài, khởi động lại / deploy lại là mất các file này.</p>
            </body></html>
            """;
    }

    private static void Write(HttpListenerContext ctx, string contentType, byte[] body)
    {
        ctx.Response.ContentType = contentType;
        ctx.Response.AddHeader("Cache-Control", "no-store");
        ctx.Response.ContentLength64 = body.Length;
        ctx.Response.OutputStream.Write(body);
        ctx.Response.Close();
    }

    /// <summary>
    /// Thông báo khi chưa có dữ liệu (đang tải / lỗi kết nối sàn). Có lỗi thì trang hiện lỗi thay vì đứng trắng;
    /// khi dữ liệu chạy lại bình thường (<see cref="ClearError"/>) thì trang hiện lại chart.
    /// </summary>
    public void SetStatus(string message, bool error = false)
    {
        _statusJson = JsonSerializer.Serialize(new { status = message, error, time = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
        if (error) _error = true;
    }

    public void ClearError() => _error = false;

    // ── Danh sách coin (thanh chọn coin) ──
    private string Overview()
    {
        var books = _books!;
        var items = books.Values.Select(b =>
        {
            var (price, change) = b.Quote;
            var x = b.LastClosed;
            var strategy = b.Strategy;
            var regime = x is null ? (false, "") : strategy.Regime(x);
            int longOk = x is null ? 0 : strategy.LongConditions(x).Count(c => c.Ok);
            int shortOk = x is null ? 0 : strategy.ShortConditions(x).Count(c => c.Ok);
            int total = x is null ? 0 : strategy.LongConditions(x).Count;
            var trade = _session?.Account.OpenFor(b.Coin);
            return new
            {
                coin = b.Coin, symbol = b.Display, price, change,
                sideway = regime.Item1, regime = regime.Item2,
                best = Math.Max(longOk, shortOk), total, bias = longOk >= shortOk ? "LONG" : "SHORT",
                position = trade is null ? null : new
                {
                    side = trade.Side == Side.Long ? "LONG" : "SHORT",
                    pnl = _session!.Account.Unrealized(trade, price),
                },
                strategyPosition = strategy.Position is { } p ? (p == Side.Long ? "LONG" : "SHORT") : null,
            };
        });
        return JsonSerializer.Serialize(items, JsonOpts);
    }

    // ── Trạng thái đầy đủ một coin ──
    private string? State(CoinBook book)
    {
        var f = book.Frame(_engine!.Market, _interval, _engine.Note(), CacheFor);
        if (f is null) return null;
        var session = _session;
        var acc = session?.Account;
        var settings = _settings!;

        int start = Math.Max(0, f.Candles.Count - MaxCandles);
        long Sec(DateTimeOffset t) => t.ToUnixTimeSeconds();
        var candles = new List<object>();
        var emaFast = new List<object>();
        var emaSlow = new List<object>();
        var regime = new List<object>();
        for (int i = start; i < f.Candles.Count; i++)
        {
            var c = f.Candles[i];
            var s = f.Series.At(i);
            candles.Add(new { time = Sec(c.OpenTime), open = c.Open, high = c.High, low = c.Low, close = c.Close });
            // dải trạng thái dưới chart: xám = sideway, xanh/đỏ nhạt = có xu hướng tăng/giảm
            bool side = i < f.Sideway.Count && f.Sideway[i];
            regime.Add(new
            {
                time = Sec(c.OpenTime), value = 1,
                color = side ? "rgba(139,147,167,.55)" : s.PlusDi >= s.MinusDi ? "rgba(34,197,94,.35)" : "rgba(239,68,68,.35)",
            });
            if (!double.IsNaN(s.EmaFast)) emaFast.Add(new { time = Sec(c.OpenTime), value = s.EmaFast });
            if (!double.IsNaN(s.EmaSlow)) emaSlow.Add(new { time = Sec(c.OpenTime), value = s.EmaSlow });
        }

        // Điểm vào/ra theo chiến lược (giống chart console)
        var viewStart = f.Candles[start].OpenTime;
        var trades = Trade.FromMarkers(f.Markers);
        var markers = new List<(long Time, object M)>();
        foreach (var t in trades)
        {
            bool isLong = t.Side == Side.Long;
            if (t.Entry.Time >= viewStart)
                markers.Add((Sec(t.Entry.Time), new
                {
                    time = Sec(t.Entry.Time), position = isLong ? "belowBar" : "aboveBar",
                    shape = isLong ? "arrowUp" : "arrowDown", color = isLong ? "#22c55e" : "#ef4444",
                    text = isLong ? "LONG" : "SHORT",
                }));
            if (t.Exit is { } ex && ex.Time >= viewStart)
                markers.Add((Sec(ex.Time), new
                {
                    time = Sec(ex.Time), position = isLong ? "aboveBar" : "belowBar",
                    shape = isLong ? "arrowDown" : "arrowUp",
                    color = t.Outcome == "TP" ? "#22c55e" : t.Outcome == "SL" ? "#ef4444" : "#eab308",
                    text = t.Outcome,
                }));
        }
        var last = f.Candles[^1];
        if (f.LastIsLive)
        {
            foreach (var p in f.Previews)
            {
                bool buy = (p.Type == SignalType.Open) == (p.Side == Side.Long);
                markers.Add((Sec(last.OpenTime), new
                {
                    time = Sec(last.OpenTime), position = buy ? "belowBar" : "aboveBar",
                    shape = buy ? "arrowUp" : "arrowDown", color = "#eab308",
                    text = p.Type == SignalType.Open ? $"{(p.Side == Side.Long ? "LONG" : "SHORT")}?" : $"{p.Outcome}?",
                }));
            }
        }

        var open = trades.Count > 0 && trades[^1].Exit is null ? trades[^1] : null;
        var preview = f.Previews.FirstOrDefault();
        var snap = f.Series.At(f.Series.Count - 1);
        var now = DateTimeOffset.UtcNow;
        double PriceOf(string coin) => coin == book.Coin ? last.Close : session?.PriceOf(coin) ?? double.NaN;

        // Vị thế kiểu Binance: mọi lệnh đang mở của tài khoản (mọi coin) + lệnh của chiến lược coin này nếu nằm ngoài phiên
        var positions = new List<object>();
        foreach (var t in acc?.OpenTrades ?? [])
            positions.Add(Position(t.Coin, t.EntrySignal, t.EntryTime, t.Margin, t.Leverage, acc!.FeePct, PriceOf(t.Coin), true,
                t.Notes(settings, acc.FeePct)));
        if (open is not null && acc?.OpenFor(book.Coin) is null)
        {
            double lev = Math.Min(_leverage, book.MaxLeverage);
            positions.Add(Position(book.Coin, open.Entry.Signal, open.Entry.Time, _stake, lev, _feePct, last.Close, false,
                TradeNotes.Explain(open.Entry.Signal, settings, _stake, lev, _feePct)));
        }

        object Position(string coin, Signal e, DateTimeOffset time, double margin, double lev, double fee, double mark, bool inSession,
            List<NoteSection> notes)
        {
            double qty = margin * lev / e.Price;
            int dir = e.Side == Side.Long ? 1 : -1;
            // PNL chưa chốt kiểu Binance: chưa trừ phí; ước tính thêm phí 2 chiều để biết lãi ròng nếu đóng ngay
            double pnl = double.IsNaN(mark) ? 0 : Math.Max(dir * qty * (mark - e.Price), -margin);
            double fees = qty * (e.Price + (double.IsNaN(mark) ? e.Price : mark)) * fee;
            return new
            {
                coin, symbol = coin + "USDT.P",
                side = e.Side == Side.Long ? "LONG" : "SHORT", inSession, entryTime = time.ToUnixTimeMilliseconds(),
                leverage = lev, qty, notional = qty * mark, margin, entry = e.Price, mark,
                liq = PaperAccount.LiquidationPrice(e.Side, e.Price, lev),
                tp = e.TakeProfit, sl = e.StopLoss, pnl, roe = pnl / margin, fees, net = pnl - fees,
                tpUsd = qty * Math.Abs(e.TakeProfit - e.Price), slUsd = qty * Math.Abs(e.Price - e.StopLoss),
                rr = Math.Abs(e.TakeProfit - e.Price) / Math.Abs(e.Price - e.StopLoss),
                notes,
            };
        }

        var allTrades = acc?.Snapshot() ?? [];
        var state = new
        {
            coin = book.Coin, symbol = f.Symbol, market = f.Market, interval = f.Interval,
            price = last.Close, change = last.Close / last.Open - 1,
            updated = now.ToUnixTimeMilliseconds(),
            indicators = new
            {
                emaFast = snap.EmaFast, emaSlow = snap.EmaSlow, hist = snap.Hist, rsi = snap.Rsi, atr = snap.Atr,
                adx = snap.Adx, plusDi = snap.PlusDi, minusDi = snap.MinusDi, chop = snap.Chop, vol = snap.VolumeRatio,
                bbWidth = (snap.BbUpper - snap.BbLower) / snap.Close,
            },
            settings = new
            {
                name = settings.Name, mode = settings.EntryMode, fast = settings.FastEma, slow = settings.SlowEma,
                adxMin = settings.AdxMin, chopMax = settings.ChopMax,
            },
            regime = new { sideway = f.Sideway.Count > 0 && f.Sideway[^1], label = f.RegimeLabel },
            candles, emaFast, emaSlow, regimeBars = regime,
            markers = markers.OrderBy(m => m.Time).Select(m => m.M),
            position = open is null ? null : new
            {
                side = open.Side == Side.Long ? "LONG" : "SHORT",
                entry = open.EntryPrice, tp = open.TakeProfit, sl = open.StopLoss,
                entryTime = Sec(open.Entry.Time), pnl = open.ReturnAt(last.Close), rr = open.RiskReward,
            },
            positions,
            preview = preview is null ? null : new
            {
                type = preview.Type == SignalType.Open ? "open" : "close",
                side = preview.Side == Side.Long ? "LONG" : "SHORT",
                price = preview.Price, tp = preview.TakeProfit, sl = preview.StopLoss, reason = preview.Reason,
                rr = preview.Plan?.RiskReward,
            },
            longConditions = f.LongConditions.Select(c => new { name = c.Name, ok = c.Ok }),
            shortConditions = f.ShortConditions.Select(c => new { name = c.Name, ok = c.Ok }),
            note = f.Note,
            session = acc is null ? null : new
            {
                continuous = acc.Continuous,
                start = acc.Start.ToUnixTimeMilliseconds(),
                end = acc.Continuous ? (long?)null : acc.End.ToUnixTimeMilliseconds(),
                remaining = acc.Continuous ? 0 : Math.Max(0, (int)(acc.End - now).TotalSeconds),
                uptime = PaperSession.Uptime(now - acc.Start),
                totalTrades = allTrades.Count,
                capital = acc.InitialCapital, stake = acc.MarginPerTrade, leverage = acc.Leverage, fee = acc.FeePct,
                drawdown = acc.Drawdown, maxDrawdown = acc.MaxDrawdown, halted = acc.Halted,
                equity = acc.Equity(PriceOf), balance = acc.Balance, pnl = acc.TotalPnl,
                wins = acc.Wins, losses = acc.Losses, openCount = acc.OpenTrades.Count,
                hasReport = session is not null && File.Exists(session.ReportPath),
                // chạy liên tục lâu thì danh sách dài: web chỉ hiện 200 lệnh gần nhất, Excel giữ đủ tất cả
                trades = allTrades.AsEnumerable().Reverse().Take(200).Select(t => new
                {
                    no = t.No, coin = t.Coin, side = t.Side == Side.Long ? "LONG" : "SHORT",
                    entryTime = t.EntryTime.ToUnixTimeMilliseconds(), entry = t.EntryPrice, tp = t.TakeProfit, sl = t.StopLoss,
                    liq = t.LiquidationPrice, leverage = t.Leverage,
                    rr = Math.Abs(t.TakeProfit - t.EntryPrice) / Math.Abs(t.EntryPrice - t.StopLoss),
                    exitTime = t.ExitTime?.ToUnixTimeMilliseconds(), exit = t.ExitPrice,
                    outcome = t.Outcome ?? "ĐANG MỞ", pnl = t.IsOpen ? (double?)null : t.Pnl, fees = t.Fees,
                    notes = t.Notes(settings, acc.FeePct),
                }),
            },
        };
        return JsonSerializer.Serialize(state, JsonOpts);
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    public void Dispose()
    {
        try { _listener.Stop(); _listener.Close(); } catch { /* đã đóng */ }
    }
}
