using System.Collections.Concurrent;
using ClosedXML.Excel;

namespace BtcSignalBot;

/// <summary>Một lệnh giao dịch giả lập (paper trade).</summary>
public sealed class PaperTrade
{
    public int No { get; init; }
    public string Coin { get; init; } = "BTC";   // BTC, ETH, SOL…
    public Side Side { get; init; }
    public DateTimeOffset EntryTime { get; init; }
    public double EntryPrice { get; init; }
    public double TakeProfit { get; init; }
    public double StopLoss { get; init; }
    public double Margin { get; init; }      // tiền bỏ vào lệnh (vd. 10$)
    public double Leverage { get; init; }    // đòn bẩy của lệnh (đã giới hạn theo mức tối đa sàn cho coin này)
    public double Notional { get; init; }    // giá trị vị thế = Margin × đòn bẩy
    public double Quantity { get; init; }    // số coin
    public double LiquidationPrice { get; init; }
    public string EntryReason { get; init; } = "";
    public required Signal EntrySignal { get; init; }   // giữ lại để giải thích lý do vào lệnh / đặt TP-SL

    public DateTimeOffset? ExitTime { get; set; }
    public double? ExitPrice { get; set; }
    public string? Outcome { get; set; }     // TP / SL / THOÁT / THANH LÝ / HẾT GIỜ
    public string? ExitReason { get; set; }
    public double Fees { get; set; }
    public double Pnl { get; set; }          // lãi/lỗ ròng sau phí ($)
    public double EquityAfter { get; set; }

    /// <summary>Ghi chú đọc lại từ file Excel (lệnh khôi phục sau khi khởi động lại không còn số liệu chỉ báo gốc).</summary>
    public string? SavedNotes { get; init; }

    public bool IsOpen => ExitTime is null;

    /// <summary>Ghi chú của lệnh: dựng lại từ chỉ báo nếu còn, không thì dùng bản đã lưu trong Excel.</summary>
    public List<NoteSection> Notes(StrategySettings s, double feePct) =>
        EntrySignal.Context is null && SavedNotes is not null
            ? [new NoteSection("Ghi chú (đọc lại từ file Excel)", SavedNotes.Split('\n', StringSplitOptions.RemoveEmptyEntries))]
            : TradeNotes.Explain(EntrySignal, s, Margin, Leverage, feePct, Outcome, ExitReason, ExitPrice, IsOpen ? null : Pnl);

    public double GrossPnl(double price) =>
        Side == Side.Long ? Quantity * (price - EntryPrice) : Quantity * (EntryPrice - price);
}

/// <summary>
/// Tài khoản giả lập chung cho nhiều coin: vốn ban đầu cố định, mỗi lệnh dùng một khoản ký quỹ cố định (không gộp lãi),
/// tính phí 2 chiều. Mỗi coin tối đa 1 lệnh mở, nhiều coin mở song song được; hết ký quỹ trống thì bỏ lệnh mới.
/// Chỉ nhận lệnh mở trong khoảng [Start, End). End = MaxValue: chạy liên tục, không bao giờ hết phiên.
/// Isolated margin: giá đi ngược ~(1/đòn bẩy − tỷ lệ ký quỹ duy trì) là bị THANH LÝ, mất hết ký quỹ của lệnh.
/// </summary>
public sealed class PaperAccount(
    double capital, double margin, double leverage, double feePct, DateTimeOffset start, DateTimeOffset end,
    double marginPct = 0, double maxDrawdown = 0)
{
    /// <summary>Tỷ lệ ký quỹ duy trì bậc nhỏ nhất (~0.4%).</summary>
    public const double MaintenanceMarginRate = 0.004;

    public double InitialCapital => capital;
    /// <summary>Tiền mỗi lệnh: cố định, hoặc <c>marginPct</c> × vốn hiện tại (lãi thì tăng dần, lỗ thì tự giảm).</summary>
    public double MarginPerTrade { get { lock (_gate) return marginPct > 0 ? Math.Max(BalanceUnlocked(), 0) * marginPct : margin; } }
    public double MaxDrawdown => maxDrawdown;

    /// <summary>Mức sụt của vốn đã chốt so với đỉnh (0.2 = 20%).</summary>
    public double Drawdown
    {
        get
        {
            lock (_gate)
            {
                double balance = capital, peak = capital;
                foreach (var t in Trades.Where(t => !t.IsOpen).OrderBy(t => t.ExitTime))
                {
                    balance += t.Pnl;
                    peak = Math.Max(peak, balance);
                }
                return 1 - balance / peak;
            }
        }
    }

    /// <summary>Đã sụt quá ngưỡng cho phép: không mở lệnh mới (lệnh đang mở vẫn được quản lý tới khi thoát).</summary>
    public bool Halted => maxDrawdown > 0 && Drawdown >= maxDrawdown;
    public double Leverage => leverage;   // đòn bẩy mong muốn; từng lệnh có thể thấp hơn nếu coin không cho phép
    public double FeePct => feePct;
    public DateTimeOffset Start => start;
    public DateTimeOffset End => end;
    public bool Continuous => end == DateTimeOffset.MaxValue;

    public static double LiquidationPrice(Side side, double entry, double leverage)
    {
        double move = Math.Max(1 / leverage - MaintenanceMarginRate, 0);
        return side == Side.Long ? entry * (1 - move) : entry * (1 + move);
    }

    /// <summary>
    /// Đòn bẩy cao nhất mà giá thanh lý vẫn nằm xa hơn SL (chừa 20%). Vượt mức này thì SL vô dụng: lệnh cháy hết ký quỹ
    /// trước khi kịp cắt lỗ.
    /// </summary>
    public static double SafeLeverage(double entry, double stopLoss)
    {
        double slDist = Math.Abs(entry - stopLoss) / entry;
        return double.IsNaN(slDist) ? 1 : Math.Max(1, Math.Floor(10 / (slDist * 1.2 + MaintenanceMarginRate)) / 10);
    }

    private readonly object _gate = new();   // engine ghi, web đọc từ luồng khác
    public List<PaperTrade> Trades { get; } = [];

    /// <summary>Ảnh chụp danh sách lệnh (an toàn khi đọc từ luồng web).</summary>
    public List<PaperTrade> Snapshot() { lock (_gate) return [.. Trades]; }

    public PaperTrade? OpenFor(string coin) { lock (_gate) return Trades.FirstOrDefault(t => t.IsOpen && t.Coin == coin); }
    public List<PaperTrade> OpenTrades { get { lock (_gate) return Trades.Where(t => t.IsOpen).ToList(); } }

    /// <summary>Vốn đã chốt (chưa tính lệnh đang mở).</summary>
    public double Balance { get { lock (_gate) return capital + Trades.Where(t => !t.IsOpen).Sum(t => t.Pnl); } }

    /// <summary>Ký quỹ còn trống để mở lệnh mới.</summary>
    public double FreeMargin { get { lock (_gate) return Balance - Trades.Where(t => t.IsOpen).Sum(t => t.Margin); } }

    /// <summary>Lãi/lỗ tạm tính của một lệnh đang mở nếu đóng ở <paramref name="price"/> (trừ phí đóng dự kiến).</summary>
    public double Unrealized(PaperTrade o, double price) =>
        double.IsNaN(price) ? -o.Fees : Math.Max(o.GrossPnl(price), -o.Margin) - o.Fees - o.Quantity * price * feePct;

    /// <summary>Tài sản = vốn đã chốt + lãi/lỗ tạm tính của mọi lệnh đang mở.</summary>
    public double Equity(Func<string, double> priceOf) => Balance + OpenTrades.Sum(o => Unrealized(o, priceOf(o.Coin)));

    /// <summary>
    /// Kiểm tra thanh lý rồi TP/SL theo giá của chính lệnh (gọi với nến đang chạy hoặc vừa đóng, TRƯỚC khi xử lý tín hiệu).
    /// Tự kiểm tra (không chỉ chờ tín hiệu chiến lược) để lệnh khôi phục từ Excel sau khi khởi động lại vẫn đóng đúng.
    /// </summary>
    public PaperTrade? OnCandle(string coin, Candle c, DateTimeOffset time)
    {
        lock (_gate)
        {
            if (Trades.FirstOrDefault(t => t.IsOpen && t.Coin == coin) is not { } o) return null;
            bool isLong = o.Side == Side.Long;
            bool liqBeforeSl = isLong ? o.LiquidationPrice > o.StopLoss : o.LiquidationPrice < o.StopLoss;
            bool liqHit = isLong ? c.Low <= o.LiquidationPrice : c.High >= o.LiquidationPrice;
            if (liqBeforeSl && liqHit)
            {
                o.ExitTime = time;
                o.ExitPrice = o.LiquidationPrice;
                o.Outcome = "THANH LÝ";
                o.ExitReason = $"Giá chạm mức thanh lý (đòn bẩy {o.Leverage:0.#}x)";
                o.Pnl = -o.Margin - o.Fees; // mất toàn bộ ký quỹ + phí mở lệnh
                o.EquityAfter = BalanceUnlocked();
                return o;
            }

            // Nến chạm cả SL và TP: không biết cái nào trước -> giả định xấu nhất là SL (giống chiến lược)
            if (isLong ? c.Low <= o.StopLoss : c.High >= o.StopLoss) { Close(o, time, o.StopLoss, "SL", "Chạm SL"); return o; }
            if (isLong ? c.High >= o.TakeProfit : c.Low <= o.TakeProfit) { Close(o, time, o.TakeProfit, "TP", "Chạm TP"); return o; }
            return null;
        }
    }

    /// <summary>
    /// Nhận tín hiệu từ chiến lược của một coin. <paramref name="time"/> = lúc nến tín hiệu ĐÓNG.
    /// <paramref name="maxLeverage"/>: đòn bẩy tối đa sàn cho phép với coin này.
    /// </summary>
    public PaperTrade? OnSignal(string coin, Signal s, DateTimeOffset time, double maxLeverage = double.MaxValue)
    {
        lock (_gate)
        {
            var open = Trades.FirstOrDefault(t => t.IsOpen && t.Coin == coin);
            if (s.Type == SignalType.Open && open is null && time >= start && time < end) // lúc hết giờ thì không mở lệnh mới
            {
                if (Halted) return null;
                double used = MarginPerTrade * s.SizeFactor;
                if (used <= 0) return null;
                if (BalanceUnlocked() - Trades.Where(t => t.IsOpen).Sum(t => t.Margin) < used) return null; // hết ký quỹ trống
                double lev = Math.Min(Math.Min(leverage, maxLeverage), SafeLeverage(s.Price, s.StopLoss));
                double notional = used * lev;
                var t = new PaperTrade
                {
                    No = Trades.Count + 1,
                    Coin = coin,
                    Side = s.Side,
                    EntryTime = time,
                    EntryPrice = s.Price,
                    TakeProfit = s.TakeProfit,
                    StopLoss = s.StopLoss,
                    Margin = used,
                    Leverage = lev,
                    Notional = notional,
                    Quantity = notional / s.Price,
                    LiquidationPrice = LiquidationPrice(s.Side, s.Price, lev),
                    EntryReason = s.Reason,
                    EntrySignal = s,
                    Fees = notional * feePct,
                };
                Trades.Add(t);
                return t;
            }
            if (s.Type == SignalType.Close && open is not null && open.Side == s.Side)
            {
                Close(open, time, s.Price, s.Outcome, s.Reason);
                return open;
            }
            return null;
        }
    }

    /// <summary>Hết phiên có hạn: đóng mọi lệnh còn mở ở giá thị trường.</summary>
    public void Finish(DateTimeOffset time, Func<string, double> priceOf)
    {
        lock (_gate)
            foreach (var o in Trades.Where(t => t.IsOpen).ToList())
                if (!double.IsNaN(priceOf(o.Coin))) Close(o, time, priceOf(o.Coin), "HẾT GIỜ", "Đóng khi hết thời gian thử");
    }

    private void Close(PaperTrade o, DateTimeOffset time, double price, string outcome, string reason)
    {
        o.ExitTime = time;
        o.ExitPrice = price;
        o.Outcome = outcome;
        o.ExitReason = reason;
        o.Fees += o.Quantity * price * feePct;
        o.Pnl = Math.Max(o.GrossPnl(price), -o.Margin) - o.Fees;
        o.EquityAfter = BalanceUnlocked();
    }

    private double BalanceUnlocked() => capital + Trades.Where(t => !t.IsOpen).Sum(t => t.Pnl);

    // ── Thống kê ──
    public List<PaperTrade> Closed { get { lock (_gate) return Trades.Where(t => !t.IsOpen).ToList(); } }
    public int Wins => Closed.Count(t => t.Pnl > 0);
    public int Losses => Closed.Count(t => t.Pnl <= 0);
    public double TotalPnl => Closed.Sum(t => t.Pnl);
    public double WinRate => Closed is { Count: > 0 } c ? (double)c.Count(t => t.Pnl > 0) / c.Count : 0;
}

/// <summary>Một phiên chạy thử: tài khoản giả lập dùng chung cho các coin + nơi lưu báo cáo Excel.</summary>
public sealed class PaperSession(
    PaperAccount account, string reportPath, string label, string market, string interval, StrategySettings s)
{
    public PaperAccount Account => account;
    public string ReportPath { get; private set; } = reportPath;

    /// <summary>Giá mới nhất của từng coin (engine cập nhật liên tục).</summary>
    public ConcurrentDictionary<string, double> Prices { get; } = new();
    public double PriceOf(string coin) => Prices.TryGetValue(coin, out var p) ? p : double.NaN;
    public bool HasPrices => !Prices.IsEmpty;

    private readonly object _saveGate = new();

    /// <summary>Ghi file Excel. Nếu file đang mở trong Excel (bị khóa) thì lưu sang tên khác.</summary>
    public void Save(DateTimeOffset now)
    {
        lock (_saveGate)
        {
            try
            {
                ExcelReport.Save(ReportPath, account, label, market, interval, s, now);
            }
            catch (IOException)
            {
                ReportPath = Path.Combine(Path.GetDirectoryName(ReportPath)!,
                    $"{Path.GetFileNameWithoutExtension(ReportPath)}_{DateTime.Now:HHmmss}.xlsx");
                ExcelReport.Save(ReportPath, account, label, market, interval, s, now);
            }
        }
    }

    public static string Uptime(TimeSpan t) => t.TotalDays >= 1 ? $"{(int)t.TotalDays} ngày {t.Hours} giờ" : $"{t.Hours} giờ {t.Minutes} phút";

    /// <summary>Một dòng trạng thái để hiện trên chart.</summary>
    public string StatusLine(DateTimeOffset now)
    {
        var left = account.End - now;
        double eq = account.Equity(PriceOf);
        var open = account.OpenTrades;
        string openText = open.Count > 0 ? $", đang mở {string.Join(" ", open.Select(o => $"{o.Coin} {(o.Side == Side.Long ? "L" : "S")}"))}" : "";
        string time = account.Continuous
            ? $"chạy liên tục từ {account.Start.ToLocalTime():dd/MM HH:mm} ({Uptime(now - account.Start)})"
            : left > TimeSpan.Zero ? $"còn {left:hh\\:mm\\:ss}" : "HẾT GIỜ, chờ lệnh chạm TP/SL";
        return $"PHIÊN THỬ: {time} │ " +
               $"x{account.Leverage:0.#} · Vốn {account.InitialCapital:N2}$ → {eq:N2}$ ({(eq / account.InitialCapital - 1):+0.000%;-0.000%}) │ " +
               $"{account.Closed.Count} lệnh đã đóng{openText}" +
               (account.Halted ? $" │ ⛔ NGỪNG MỞ LỆNH: vốn sụt {account.Drawdown:0%} ≥ ngưỡng {account.MaxDrawdown:0%}" : "");
    }

    public void PrintSummary(DateTimeOffset end)
    {
        var acc = account;
        var trades = acc.Snapshot();
        Console.WriteLine();
        Console.WriteLine($"══ TỔNG KẾT {label} {interval} · {acc.Start.ToLocalTime():dd/MM HH:mm} → {end.ToLocalTime():dd/MM HH:mm} ══");
        Console.WriteLine($"  Vốn {acc.InitialCapital:N2}$, mỗi lệnh {acc.MarginPerTrade:N2}$ × tối đa {acc.Leverage:0.#}x, phí {acc.FeePct:0.00#%}/chiều");
        if (trades.Count == 0) Console.WriteLine("  Không có lệnh nào trong thời gian thử.");
        foreach (var t in trades.TakeLast(30))
        {
            var old = Console.ForegroundColor;
            Console.ForegroundColor = t.Pnl > 0 ? ConsoleColor.Green : t.Pnl < 0 ? ConsoleColor.Red : old;
            Console.WriteLine(
                $"  #{t.No} {t.Coin,-5} {(t.Side == Side.Long ? "LONG " : "SHORT")}  vào {t.EntryTime.ToLocalTime():dd/MM HH:mm} @ {t.EntryPrice:N4}" +
                $"  →  ra {t.ExitTime?.ToLocalTime():dd/MM HH:mm} @ {t.ExitPrice:N4}  {t.Outcome ?? "ĐANG MỞ",-8} {t.Pnl,8:+0.0000;-0.0000}$");
            Console.ForegroundColor = old;
        }
        Console.WriteLine($"  Lệnh: {acc.Closed.Count} (thắng {acc.Wins}, thua {acc.Losses}, tỷ lệ thắng {acc.WinRate:P0})");
        Console.WriteLine($"  Lãi/lỗ ròng: {acc.TotalPnl:+0.0000;-0.0000}$  →  tài sản {acc.Balance:N2}$ ({acc.TotalPnl / acc.InitialCapital:+0.000%;-0.000%})");
        Console.WriteLine($"  Đã xuất Excel: {Path.GetFullPath(ReportPath)}");
    }
}

public static class ExcelReport
{
    private const string Money = "#,##0.00 $;[Red]-#,##0.00 $";
    private const string Price = "#,##0.00####";
    private const string Pct = "+0.00%;[Red]-0.00%";
    private const string Time = "dd/mm/yyyy hh:mm";
    private const string NotesHeader = "Ghi chú: vì sao vào lệnh, đặt SL/TP, đóng lệnh";

    public static void Save(string path, PaperAccount acc, string label, string market, string interval,
        StrategySettings s, DateTimeOffset endTime)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var trades = acc.Snapshot();
        var closed = trades.Where(t => !t.IsOpen).ToList();
        var longs = closed.Where(t => t.Side == Side.Long).ToList();
        var shorts = closed.Where(t => t.Side == Side.Short).ToList();
        double balance = acc.InitialCapital + closed.Sum(t => t.Pnl);
        double totalPnl = closed.Sum(t => t.Pnl);
        using var wb = new XLWorkbook();

        // ── Sheet Tổng kết ──
        var ws = wb.AddWorksheet("Tổng kết");
        ws.Cell(1, 1).Value = $"Tổng kết giao dịch thử {label} {interval}";
        ws.Cell(1, 1).Style.Font.SetBold().Font.SetFontSize(14);

        var rows = new (string Label, XLCellValue Value, string? Format)[]
        {
            ("Sàn", market, null),
            ("Coin", string.Join(", ", trades.Select(t => t.Coin).Distinct().DefaultIfEmpty(label)), null),
            ("Bắt đầu", acc.Start.ToLocalTime().DateTime, Time),
            (acc.Continuous ? "Cập nhật lúc" : "Kết thúc", endTime.ToLocalTime().DateTime, Time),
            ("Thời lượng (giờ)", Math.Round((endTime - acc.Start).TotalHours, 2), "0.00"),
            ("", "", null),
            ("Vốn ban đầu", acc.InitialCapital, Money),
            ("Tiền mỗi lệnh (ký quỹ, hiện tại)", acc.MarginPerTrade, Money),
            ("Sụt vốn từ đỉnh (đã chốt)", acc.Drawdown, "0.0%"),
            ("Trạng thái", acc.Halted ? $"ĐÃ NGỪNG mở lệnh mới: sụt vốn quá ngưỡng {acc.MaxDrawdown:0%}" : "Đang giao dịch", null),
            ("Đòn bẩy (tối đa)", acc.Leverage, "0\"x\""),
            ("Phí mỗi chiều", acc.FeePct, "0.00#%"),
            ("Chiến lược", s.EntryMode == EntryModes.Trend
                ? $"Trend: động lượng 14/30/60/90 ngày, vào khi |điểm| ≥ {s.TrendEntry:0.0#}, thoát khi điểm về {s.TrendExit:0.0#}; " +
                  $"SL {s.TrendSlAtr:0.#} ATR, TP {s.TrendTpR:0.#}R"
                : s.EntryMode == EntryModes.Momentum
                ? $"Momentum: bứt ≥ {s.BurstMin:0.#}× biến động 12 giờ cùng chiều xu hướng lớn, giữ {s.HoldHours:0} giờ; " +
                  $"SL {s.MomentumSlAtr:0.#} ATR, TP {s.MomentumTpR:0.#}R"
                : $"{s.Name} · {s.EntryMode}: EMA{s.FastEma}/{s.SlowEma}, MACD {s.MacdFast}/{s.MacdSlow}/{s.MacdSignal}, " +
                           $"RSI {s.RsiPeriod}, lọc sideway ADX {s.AdxMin:0} / CHOP {s.ChopMax:0.#}", null),
            ("TP / SL", s.UsesTrendScore ? "SL/TP rộng, chủ yếu thoát theo điều kiện của chiến lược" : $"SL sau đáy/đỉnh {s.SwingLookback} nến (+{s.SlAtrBuffer} ATR, {s.SlMinAtr}–{s.SlMaxAtr} ATR); " +
                        $"TP theo chiến lược (R theo ADX / đường giữa Bollinger), bỏ lệnh nếu R:R < {s.MinRR}", null),
            ("R:R trung bình", closed.Count > 0
                ? closed.Average(t => Math.Abs(t.TakeProfit - t.EntryPrice) / Math.Abs(t.EntryPrice - t.StopLoss)) : 0, "0.00"),
            ("", "", null),
            ("Số lệnh đã đóng", closed.Count, "0"),
            ("  Long", longs.Count, "0"),
            ("  Short", shorts.Count, "0"),
            ("Đang mở", trades.Count - closed.Count, "0"),
            ("Thắng / Thua", $"{closed.Count(t => t.Pnl > 0)} / {closed.Count(t => t.Pnl <= 0)}", null),
            ("Bị thanh lý", closed.Count(t => t.Outcome == "THANH LÝ"), "0"),
            ("Tỷ lệ thắng", closed.Count > 0 ? (double)closed.Count(t => t.Pnl > 0) / closed.Count : 0, "0.0%"),
            ("Tổng phí", closed.Sum(t => t.Fees), Money),
            ("Lãi/lỗ Long", longs.Sum(t => t.Pnl), Money),
            ("Lãi/lỗ Short", shorts.Sum(t => t.Pnl), Money),
            ("Lãi/lỗ ròng", totalPnl, Money),
            ("", "", null),
            ("Tài sản cuối (đã chốt)", balance, Money),
            ("Tài sản tăng/giảm", totalPnl / acc.InitialCapital, Pct),
            ("Lãi/lỗ so với tổng ký quỹ đã vào lệnh",
                closed.Count > 0 ? totalPnl / closed.Sum(t => t.Margin) : 0, Pct),
        };
        for (int i = 0; i < rows.Length; i++)
        {
            var (lbl, value, format) = rows[i];
            ws.Cell(i + 3, 1).Value = lbl;
            ws.Cell(i + 3, 2).Value = value;
            if (format is not null) ws.Cell(i + 3, 2).Style.NumberFormat.Format = format;
            if (lbl is "Lãi/lỗ ròng" or "Tài sản cuối (đã chốt)" or "Tài sản tăng/giảm")
                ws.Range(i + 3, 1, i + 3, 2).Style.Font.SetBold();
        }
        ws.Cell(rows.Length + 4, 1).Value = "Giao dịch giả lập, không phải lời khuyên đầu tư. " +
                                            (s.UsesTrendScore
                                                ? "Lệnh đóng theo điều kiện thoát của chiến lược (giá đóng nến), hoặc khi chạm TP/SL."
                                                : "Mỗi lệnh chạy đủ chu kỳ: chỉ đóng khi chạm TP hoặc SL (khớp đúng giá TP/SL).");
        ws.Cell(rows.Length + 4, 1).Style.Font.SetItalic().Font.SetFontColor(XLColor.Gray);
        ws.Column(1).Width = 38;
        ws.Column(2).Width = 60;
        ws.Column(2).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Left);

        // ── Sheet Theo coin ──
        var wc = wb.AddWorksheet("Theo coin");
        string[] coinHeaders = ["Coin", "Lệnh đã đóng", "Thắng", "Tỷ lệ thắng", "Lãi/lỗ ($)", "Phí ($)", "Đang mở"];
        for (int c = 0; c < coinHeaders.Length; c++) wc.Cell(1, c + 1).Value = coinHeaders[c];
        StyleHeader(wc.Range(1, 1, 1, coinHeaders.Length));
        int cr = 2;
        foreach (var g in trades.GroupBy(t => t.Coin).OrderByDescending(g => g.Where(t => !t.IsOpen).Sum(t => t.Pnl)))
        {
            var done = g.Where(t => !t.IsOpen).ToList();
            wc.Cell(cr, 1).Value = g.Key;
            wc.Cell(cr, 2).Value = done.Count;
            wc.Cell(cr, 3).Value = done.Count(t => t.Pnl > 0);
            wc.Cell(cr, 4).Value = done.Count > 0 ? (double)done.Count(t => t.Pnl > 0) / done.Count : 0;
            wc.Cell(cr, 5).Value = done.Sum(t => t.Pnl);
            wc.Cell(cr, 6).Value = done.Sum(t => t.Fees);
            wc.Cell(cr, 7).Value = g.Count(t => t.IsOpen);
            cr++;
        }
        wc.Column(4).Style.NumberFormat.Format = "0.0%";
        wc.Columns(5, 6).Style.NumberFormat.Format = Money;
        wc.Columns().AdjustToContents();

        // ── Sheet Lệnh ──
        var wt = wb.AddWorksheet("Lệnh");
        string[] headers =
        [
            "#", "Coin", "Chiều", "Thời gian vào", "Giá vào", "TP", "SL", "Thời gian ra", "Giá ra", "Kết quả",
            "Thời gian giữ (phút)", "Margin ($)", "Đòn bẩy", "Giá trị vị thế ($)", "Số lượng coin", "Phí ($)",
            "Lãi/lỗ ($)", "Lãi/lỗ % trên margin", "Tài sản sau lệnh ($)", "Lý do vào", "Lý do ra", "Giá thanh lý", "R:R",
            NotesHeader,
        ];
        for (int c = 0; c < headers.Length; c++) wt.Cell(1, c + 1).Value = headers[c];
        var head = wt.Range(1, 1, 1, headers.Length);
        StyleHeader(head);
        int Col(string name) => Array.IndexOf(headers, name) + 1;

        int r = 2;
        foreach (var t in trades)
        {
            wt.Cell(r, Col("#")).Value = t.No;
            wt.Cell(r, Col("Coin")).Value = t.Coin;
            wt.Cell(r, Col("Chiều")).Value = t.Side == Side.Long ? "LONG" : "SHORT";
            wt.Cell(r, Col("Thời gian vào")).Value = t.EntryTime.ToLocalTime().DateTime;
            wt.Cell(r, Col("Giá vào")).Value = t.EntryPrice;
            wt.Cell(r, Col("TP")).Value = t.TakeProfit;
            wt.Cell(r, Col("SL")).Value = t.StopLoss;
            if (t.ExitTime is { } xt)
            {
                wt.Cell(r, Col("Thời gian ra")).Value = xt.ToLocalTime().DateTime;
                wt.Cell(r, Col("Giá ra")).Value = t.ExitPrice!.Value;
                wt.Cell(r, Col("Kết quả")).Value = t.Outcome;
                wt.Cell(r, Col("Thời gian giữ (phút)")).Value = Math.Round((xt - t.EntryTime).TotalMinutes);
                wt.Cell(r, Col("Lãi/lỗ ($)")).Value = t.Pnl;
                wt.Cell(r, Col("Lãi/lỗ % trên margin")).Value = t.Pnl / t.Margin;
                wt.Cell(r, Col("Tài sản sau lệnh ($)")).Value = t.EquityAfter;
            }
            else wt.Cell(r, Col("Kết quả")).Value = "ĐANG MỞ";
            wt.Cell(r, Col("Margin ($)")).Value = t.Margin;
            wt.Cell(r, Col("Đòn bẩy")).Value = t.Leverage;
            wt.Cell(r, Col("Giá trị vị thế ($)")).Value = t.Notional;
            wt.Cell(r, Col("Số lượng coin")).Value = t.Quantity;
            wt.Cell(r, Col("Phí ($)")).Value = t.Fees;
            wt.Cell(r, Col("Lý do vào")).Value = t.EntryReason;
            wt.Cell(r, Col("Lý do ra")).Value = t.ExitReason;
            wt.Cell(r, Col("Giá thanh lý")).Value = t.LiquidationPrice;
            wt.Cell(r, Col("R:R")).Value = Math.Abs(t.TakeProfit - t.EntryPrice) / Math.Abs(t.EntryPrice - t.StopLoss);
            wt.Cell(r, Col("R:R")).Style.NumberFormat.Format = "\"1:\"0.00";
            wt.Cell(r, Col(NotesHeader)).Value = t.EntrySignal.Context is null && t.SavedNotes is not null
                ? t.SavedNotes
                : TradeNotes.ToText(t.Notes(s, acc.FeePct));
            wt.Cell(r, Col(NotesHeader)).Style.Alignment.SetWrapText(true).Alignment.SetVertical(XLAlignmentVerticalValues.Top);

            wt.Cell(r, Col("Chiều")).Style.Font.SetFontColor(t.Side == Side.Long ? XLColor.FromHtml("#107C41") : XLColor.FromHtml("#C00000"));
            if (!t.IsOpen)
                wt.Range(r, Col("Lãi/lỗ ($)"), r, Col("Lãi/lỗ % trên margin")).Style.Fill.SetBackgroundColor(
                    t.Pnl > 0 ? XLColor.FromHtml("#E2EFDA") : XLColor.FromHtml("#FCE4D6"));
            r++;
        }
        if (trades.Count == 0) wt.Cell(2, 1).Value = "Không có lệnh nào trong thời gian thử.";

        foreach (var c in new[] { "Thời gian vào", "Thời gian ra" }) wt.Column(Col(c)).Style.NumberFormat.Format = Time;
        foreach (var c in new[] { "Giá vào", "TP", "SL", "Giá ra", "Giá thanh lý" }) wt.Column(Col(c)).Style.NumberFormat.Format = Price;
        foreach (var c in new[] { "Margin ($)", "Giá trị vị thế ($)", "Phí ($)", "Lãi/lỗ ($)", "Tài sản sau lệnh ($)" })
            wt.Column(Col(c)).Style.NumberFormat.Format = Money;
        wt.Column(Col("Đòn bẩy")).Style.NumberFormat.Format = "0\"x\"";
        wt.Column(Col("Số lượng coin")).Style.NumberFormat.Format = "0.######";
        wt.Column(Col("Lãi/lỗ % trên margin")).Style.NumberFormat.Format = Pct;
        head.Style.NumberFormat.Format = "@";
        wt.SheetView.FreezeRows(1);
        if (trades.Count > 0) wt.Range(1, 1, r - 1, headers.Length).SetAutoFilter();
        wt.Columns(1, headers.Length - 1).AdjustToContents();
        wt.Column(headers.Length).Width = 110; // cột ghi chú dài: cố định độ rộng, xuống dòng
        if (trades.Count > 0) wt.Rows(2, r - 1).AdjustToContents();

        wb.SaveAs(path);
    }

    private static void StyleHeader(IXLRange head) =>
        head.Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(XLColor.FromHtml("#1F4E78"));

    /// <summary>
    /// Đọc lại file do <see cref="Save"/> ghi: thời điểm bắt đầu và toàn bộ lệnh (để chạy liên tục: khởi động lại vẫn
    /// nối tiếp vào cùng một file). File cũ chưa có cột Coin / Đòn bẩy thì dùng <paramref name="defaultCoin"/> /
    /// <paramref name="defaultLeverage"/>.
    /// </summary>
    public static (DateTimeOffset Start, List<PaperTrade> Trades) Load(string path, string defaultCoin, double defaultLeverage)
    {
        using var wb = new XLWorkbook(path);
        DateTimeOffset Local(DateTime d) => new(d, TimeZoneInfo.Local.GetUtcOffset(d));

        var summary = wb.Worksheet("Tổng kết");
        DateTimeOffset? start = null;
        foreach (var row in summary.RowsUsed())
            if (row.Cell(1).GetString() == "Bắt đầu") start = Local(row.Cell(2).GetDateTime());
        if (start is null) throw new InvalidDataException("Không tìm thấy dòng \"Bắt đầu\" trong sheet Tổng kết");

        var ws = wb.Worksheet("Lệnh");
        var col = ws.Row(1).CellsUsed().ToDictionary(c => c.GetString(), c => c.Address.ColumnNumber);
        int C(string name) => col.TryGetValue(name, out int n) ? n : throw new InvalidDataException($"Thiếu cột \"{name}\"");
        int? Opt(params string[] names) => names.Select(n => col.TryGetValue(n, out int i) ? i : (int?)null).FirstOrDefault(i => i is not null);

        var trades = new List<PaperTrade>();
        foreach (var row in ws.RowsUsed().Skip(1))
        {
            if (!row.Cell(C("#")).TryGetValue(out double no)) continue; // dòng "Không có lệnh nào…"
            string coin = Opt("Coin") is { } cc ? row.Cell(cc).GetString() : defaultCoin;
            var side = row.Cell(C("Chiều")).GetString() == "LONG" ? Side.Long : Side.Short;
            double entry = row.Cell(C("Giá vào")).GetDouble(), tp = row.Cell(C("TP")).GetDouble(), sl = row.Cell(C("SL")).GetDouble();
            string reason = row.Cell(C("Lý do vào")).GetString();
            string outcome = row.Cell(C("Kết quả")).GetString();
            bool closed = outcome != "ĐANG MỞ";

            trades.Add(new PaperTrade
            {
                No = (int)no,
                Coin = coin,
                Side = side,
                EntryTime = Local(row.Cell(C("Thời gian vào")).GetDateTime()),
                EntryPrice = entry,
                TakeProfit = tp,
                StopLoss = sl,
                Margin = row.Cell(C("Margin ($)")).GetDouble(),
                Leverage = Opt("Đòn bẩy") is { } lc ? row.Cell(lc).GetDouble() : defaultLeverage,
                Notional = row.Cell(C("Giá trị vị thế ($)")).GetDouble(),
                Quantity = row.Cell(Opt("Số lượng coin", "Số lượng BTC") ?? C("Số lượng coin")).GetDouble(),
                LiquidationPrice = row.Cell(C("Giá thanh lý")).GetDouble(),
                EntryReason = reason,
                EntrySignal = new Signal(SignalType.Open, side, reason, entry, tp, sl),
                // lệnh còn mở sẽ có thêm phần "vì sao đóng" sau này → chỉ giữ ghi chú cũ cho lệnh đã đóng
                SavedNotes = closed ? row.Cell(C(NotesHeader)).GetString() : null,
                Fees = row.Cell(C("Phí ($)")).GetDouble(),
                ExitTime = closed ? Local(row.Cell(C("Thời gian ra")).GetDateTime()) : null,
                ExitPrice = closed ? row.Cell(C("Giá ra")).GetDouble() : null,
                Outcome = closed ? outcome : null,
                ExitReason = closed ? row.Cell(C("Lý do ra")).GetString() : null,
                Pnl = closed ? row.Cell(C("Lãi/lỗ ($)")).GetDouble() : 0,
                EquityAfter = closed ? row.Cell(C("Tài sản sau lệnh ($)")).GetDouble() : 0,
            });
        }
        return (start.Value, trades);
    }
}
