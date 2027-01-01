namespace BtcSignalBot;

/// <summary>
/// Trạng thái của một coin: nến, chiến lược (mỗi coin một bản, tối đa 1 lệnh), điểm vào/ra, nến đang chạy.
/// Engine ghi từ luồng chính, web đọc từ luồng khác → mọi truy cập đi qua <see cref="Gate"/>.
/// </summary>
public sealed class CoinBook(string coin, StrategySettings settings, int maxCandles)
{
    public string Coin => coin;
    public string Symbol => coin + "USDT";        // symbol theo kiểu sàn (BTCUSDT)
    public string Display => Symbol + ".P";       // hiển thị kiểu TradingView (BTCUSDT.P)
    public double MaxLeverage { get; set; } = double.MaxValue;
    public object Gate { get; } = new();

    private List<Candle> _candles = [];
    private MacdTrendStrategy _strategy = new(settings);
    private readonly List<TradeMarker> _markers = [];
    private Candle? _live;
    private IndicatorSnapshot? _lastClosed;
    private ChartFrame? _frameCache;
    private DateTime _frameAt;

    public bool Ready { get { lock (Gate) return _candles.Count > 0; } }
    public MacdTrendStrategy Strategy { get { lock (Gate) return _strategy; } }
    /// <summary>Tín hiệu mở của lệnh chiến lược đang giữ (null nếu không có lệnh).</summary>
    public TradeMarker? OpenSignal
    {
        get { lock (Gate) return _strategy.InPosition ? _markers.FindLast(m => m.Signal.Type == SignalType.Open) : null; }
    }
    public IndicatorSnapshot? LastClosed { get { lock (Gate) return _lastClosed; } }
    public DateTimeOffset LastOpenTime { get { lock (Gate) return _candles.Count > 0 ? _candles[^1].OpenTime : DateTimeOffset.MinValue; } }

    /// <summary>Giá mới nhất và % thay đổi của nến hiện tại.</summary>
    public (double Price, double Change) Quote
    {
        get
        {
            lock (Gate)
            {
                var c = _live ?? (_candles.Count > 0 ? _candles[^1] : null);
                return c is null ? (double.NaN, 0) : (c.Close, c.Close / c.Open - 1);
            }
        }
    }

    /// <summary>
    /// Nạp lịch sử và chạy chiến lược qua từng nến để có trạng thái + điểm vào/ra cũ.
    /// <paramref name="onBar"/> (nếu có) được gọi với từng nến đã đóng — dùng cho chế độ mô phỏng --replay.
    /// </summary>
    public void Load(List<Candle> history, Action<Candle, IndicatorSnapshot, IReadOnlyList<Signal>>? onBar = null)
    {
        lock (Gate)
        {
            _candles = history;
            _strategy = new MacdTrendStrategy(settings);
            _markers.Clear();
            _live = null;
            var series = new IndicatorSeries(_candles, settings);
            for (int i = 0; i < series.Count; i++)
            {
                var x = series.At(i);
                var signals = _strategy.Evaluate(x);
                foreach (var sig in signals) _markers.Add(new TradeMarker(x.Time, sig));
                onBar?.Invoke(_candles[i], x, signals);
            }
            _lastClosed = series.Count > 0 ? series.At(series.Count - 1) : null;
            _frameCache = null;
        }
    }

    public void SetLive(Candle c) { lock (Gate) _live = c; }

    /// <summary>TP/SL của chiến lược theo giá real-time (không chờ đóng nến). Trả về tín hiệu đóng nếu vừa chạm.</summary>
    public Signal? CheckTargets(Candle c)
    {
        lock (Gate)
        {
            var exit = _strategy.CheckTargets(c.High, c.Low);
            if (exit is not null) { _markers.Add(new TradeMarker(c.OpenTime, exit)); _frameCache = null; }
            return exit;
        }
    }

    /// <summary>Nến vừa đóng: thêm vào lịch sử, tính chỉ báo, chốt tín hiệu thật (không vẽ lại).</summary>
    public (IndicatorSnapshot Snap, IReadOnlyList<Signal> Signals) OnClosed(Candle c)
    {
        lock (Gate)
        {
            if (_candles.Count > 0 && _candles[^1].OpenTime == c.OpenTime) _candles[^1] = c;
            else _candles.Add(c);
            if (_candles.Count > maxCandles) _candles.RemoveRange(0, _candles.Count - maxCandles);
            if (_live is not null && _live.OpenTime <= c.OpenTime) _live = null;

            var series = new IndicatorSeries(_candles, settings);
            var snap = series.At(series.Count - 1);
            var signals = _strategy.Evaluate(snap);
            foreach (var sig in signals) _markers.Add(new TradeMarker(snap.Time, sig));
            _lastClosed = snap;
            _frameCache = null;
            return (snap, signals);
        }
    }

    /// <summary>
    /// Khung hình cho chart (console / web). Tính lại toàn bộ chỉ báo nên đắt: lưu tạm <paramref name="maxAge"/>
    /// để nhiều người xem web cùng lúc không làm nặng server.
    /// </summary>
    public ChartFrame? Frame(string market, string interval, string note, TimeSpan maxAge)
    {
        lock (Gate)
        {
            if (_candles.Count == 0) return null;
            if (_frameCache is not null && DateTime.UtcNow - _frameAt < maxAge) return _frameCache with { Note = note };

            bool hasLive = _live is not null && _live.OpenTime > _candles[^1].OpenTime;
            var view = hasLive ? new List<Candle>(_candles) { _live! } : new List<Candle>(_candles);
            var series = new IndicatorSeries(view, settings);
            var snap = series.At(series.Count - 1);

            var sideway = new bool[series.Count];
            for (int i = Math.Max(0, series.Count - 600); i < series.Count; i++) // chỉ cần phần đang hiển thị
                sideway[i] = MacdTrendStrategy.IsSideway(series.At(i), settings) && series.At(i).IsReady;

            _frameCache = new ChartFrame(
                Display, market, interval, view, series, hasLive, [.. _markers],
                hasLive ? _strategy.Preview(snap) : [],
                _strategy.LongConditions(snap),
                _strategy.ShortConditions(snap),
                settings, note, sideway,
                _strategy.Regime(snap).Label);
            _frameAt = DateTime.UtcNow;
            return _frameCache;
        }
    }
}

/// <summary>
/// Chạy nhiều coin cùng lúc: tải lịch sử, một kết nối WebSocket chung, mỗi coin một chiến lược,
/// một tài khoản giả lập chung (nhiều lệnh song song, mỗi coin tối đa 1 lệnh).
/// </summary>
public sealed class Engine(
    IMarketData client, IReadOnlyList<CoinBook> books, string interval, TimeSpan period,
    StrategySettings settings, PaperSession? session, WebDashboard? dashboard, bool headless, string? focusCoin, int historyCandles)
{
    private readonly Dictionary<string, CoinBook> _bySymbol = books.ToDictionary(b => b.Symbol);
    public string Market => client.Market;

    /// <summary>Tải lịch sử + đòn bẩy tối đa cho mọi coin (tuần tự, có báo tiến độ lên dashboard).</summary>
    public async Task LoadAllAsync(CancellationToken ct,
        Func<CoinBook, Action<Candle, IndicatorSnapshot, IReadOnlyList<Signal>>?>? onBarFor = null)
    {
        foreach (var (b, i) in books.Select((b, i) => (b, i)))
        {
            dashboard?.SetStatus($"Đang tải {historyCandles} nến {b.Display} {interval} từ {Market}… ({i + 1}/{books.Count})");
            var candles = await client.GetHistoryAsync(b.Symbol, interval, historyCandles, ct);
            if (candles.Count < 300) throw new InvalidOperationException($"{Market} chỉ trả về {candles.Count} nến {b.Display}, không đủ để tính chỉ báo");
            try { b.MaxLeverage = await client.MaxLeverageAsync(b.Symbol, ct) ?? double.MaxValue; }
            catch (Exception) { /* không lấy được thì không giới hạn thêm */ }
            b.Load(candles, onBarFor?.Invoke(b));
            Console.WriteLine($"  {b.Display,-14} {candles.Count} nến ({candles[0].OpenTime.ToLocalTime():dd/MM HH:mm} → " +
                              $"{candles[^1].OpenTime.ToLocalTime():dd/MM HH:mm}), đòn bẩy tối đa " +
                              $"{(b.MaxLeverage == double.MaxValue ? "?" : $"{b.MaxLeverage:0}x")}");
        }
    }

    /// <summary>Sau khi mất kết nối: lấy các nến đã đóng trong lúc gián đoạn và cho chạy qua chiến lược như bình thường.</summary>
    private async Task CatchUpAsync(CancellationToken ct)
    {
        foreach (var b in books)
        {
            var recent = await client.GetHistoryAsync(b.Symbol, interval, 100, ct);
            foreach (var c in recent.Where(c => c.OpenTime > b.LastOpenTime)) HandleClosed(b, c);
        }
    }

    /// <summary>Vòng real-time. Trả về true khi phiên có hạn đã kết thúc; false khi bị dừng.</summary>
    public async Task<bool> RunAsync(CancellationToken ct)
    {
        var focus = books.FirstOrDefault(b => b.Coin == focusCoin) ?? books[0];
        var lastDraw = DateTime.MinValue;
        bool first = true;
        if (!headless) ConsoleChart.EnterScreen();
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    if (!first) await CatchUpAsync(ct);
                    first = false;
                    if (headless) Console.WriteLine($"Đang chạy real-time {books.Count} coin {interval} (headless)...");

                    bool firstMessage = true;
                    await foreach (var (symbol, candle, isClosed) in client.StreamManyAsync(books.Select(b => b.Symbol).ToList(), interval, ct))
                    {
                        if (firstMessage) { dashboard?.ClearError(); firstMessage = false; } // dữ liệu chạy lại → trang hiện lại chart
                        if (!_bySymbol.TryGetValue(symbol, out var b)) continue;
                        if (session is not null) session.Prices[b.Coin] = candle.Close;

                        // TP/SL/thanh lý khớp ngay khi giá chạm, không chờ đóng nến
                        CheckTargetsNow(b, candle);

                        if (isClosed) HandleClosed(b, candle);
                        else b.SetLive(candle);

                        if (!headless && (DateTime.UtcNow - lastDraw).TotalMilliseconds >= 500)
                        {
                            if (focus.Frame(Market, interval, Note(), TimeSpan.FromMilliseconds(400)) is { } f) ConsoleChart.Render(f);
                            lastDraw = DateTime.UtcNow;
                        }
                        if (session is not null && Finished(session)) return true;
                    }
                    Console.WriteLine("\nWebSocket bị đóng, kết nối lại...");
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { return false; }
                catch (Exception ex)
                {
                    Console.WriteLine($"\nLỗi: {ex.Message}. Thử lại sau 5 giây...");
                    dashboard?.SetStatus($"Lỗi kết nối {Market}: {ex.Message} (thử lại sau 5 giây)", error: true);
                }
                try { await Task.Delay(TimeSpan.FromSeconds(5), ct); }
                catch (OperationCanceledException) { return false; }
            }
            return false;
        }
        finally
        {
            if (!headless) ConsoleChart.LeaveScreen();
        }
    }

    public string Note() => session?.StatusLine(DateTimeOffset.UtcNow) ?? $"{books.Count} coin · {settings.Name} · {settings.EntryMode}";

    private void CheckTargetsNow(CoinBook b, Candle candle)
    {
        var now = DateTimeOffset.UtcNow;
        var closedByAccount = session?.Account.OnCandle(b.Coin, candle, now);
        var exit = b.CheckTargets(candle);
        if (exit is not null) session?.Account.OnSignal(b.Coin, exit, now);
        if (closedByAccount is not null || exit is not null)
        {
            Log(b, exit ?? new Signal(SignalType.Close, closedByAccount!.Side, closedByAccount.ExitReason ?? "", closedByAccount.ExitPrice ?? 0,
                Hit: closedByAccount.Outcome));
            session?.Save(now);
        }
    }

    private void HandleClosed(CoinBook b, Candle candle)
    {
        var closeTime = candle.OpenTime + period;
        session?.Account.OnCandle(b.Coin, candle, closeTime); // thanh lý / TP / SL trên cả nến trước khi xét tín hiệu
        var (snap, signals) = b.OnClosed(candle);
        SyncTrend(b, candle, closeTime, signals);
        foreach (var sig in signals)
        {
            session?.Account.OnSignal(b.Coin, sig, closeTime, b.MaxLeverage);
            Log(b, sig);
        }
        if (session is not null)
        {
            session.Prices[b.Coin] = candle.Close;
            session.Save(DateTimeOffset.UtcNow); // lưu dần, lỡ tắt app giữa chừng vẫn có file
        }
        if (headless)
            Console.WriteLine($"[{DateTime.Now:dd/MM HH:mm}] {b.Coin,-5} đóng {candle.Close,12:N4} · {b.Strategy.Regime(snap).Label}");
    }

    /// <summary>
    /// Lệnh Trend kéo dài nhiều tuần nên bot hay khởi động giữa chừng. Mỗi nến đóng:
    ///  - tài khoản còn lệnh mà chiến lược đã thoát/đổi chiều lúc bot tắt → đóng theo;
    ///  - (chỉ Trend) chiến lược đang giữ lệnh mà tài khoản chưa từng vào → vào theo ở giá hiện tại, giữ nguyên SL/TP.
    ///    Momentum thì không vào trễ: cú bứt đã qua.
    /// </summary>
    private void SyncTrend(CoinBook b, Candle candle, DateTimeOffset closeTime, IReadOnlyList<Signal> signals)
    {
        if (session is null || !settings.UsesTrendScore || signals.Count > 0) return;
        var acc = session.Account;
        var held = b.Strategy.Position;
        var open = acc.OpenFor(b.Coin);
        if (open is not null && open.Side != held)
        {
            var close = new Signal(SignalType.Close, open.Side, "Chiến lược đã thoát trong lúc bot dừng", candle.Close);
            if (acc.OnSignal(b.Coin, close, closeTime) is not null) Log(b, close);
            open = null;
        }
        if (settings.EntryMode == EntryModes.Trend && open is null && held is not null && b.OpenSignal is { } entry
            && !acc.Snapshot().Any(t => t.Coin == b.Coin && t.Side == held && t.EntryTime > entry.Time))
        {
            var join = entry.Signal with { Price = candle.Close, Reason = "Vào theo xu hướng đang chạy. " + entry.Signal.Reason };
            if (acc.OnSignal(b.Coin, join, closeTime, b.MaxLeverage) is not null) Log(b, join);
        }
    }

    private void Log(CoinBook b, Signal sig)
    {
        if (!headless) { Console.Beep(); return; }
        string side = sig.Side == Side.Long ? "LONG" : "SHORT";
        Console.WriteLine(sig.Type == SignalType.Open
            ? $"  >>> {b.Coin} MỞ {side} @ {sig.Price:N4} | TP {sig.TakeProfit:N4} | SL {sig.StopLoss:N4} — {sig.Reason}"
            : $"  >>> {b.Coin} ĐÓNG {side} @ {sig.Price:N4} ({sig.Outcome}) — {sig.Reason}");
    }

    // Hết giờ thì không mở lệnh mới, nhưng các lệnh đang mở được chạy tiếp tới khi chạm TP/SL
    private static bool Finished(PaperSession s) => DateTimeOffset.UtcNow >= s.Account.End && s.Account.OpenTrades.Count == 0;
}
