namespace BtcSignalBot;

public sealed class StrategySettings
{
    public string Name { get; init; } = "Swing";

    // ── Xu hướng + điểm vào ──
    public int FastEma { get; init; } = 50;
    public int SlowEma { get; init; } = 200;
    public int MacdFast { get; init; } = 12;
    public int MacdSlow { get; init; } = 26;
    public int MacdSignal { get; init; } = 9;
    public int RsiPeriod { get; init; } = 14;
    public double RsiOverbought { get; init; } = 70;   // không LONG khi RSI trên mức này
    public double RsiOversold { get; init; } = 30;     // không SHORT khi RSI dưới mức này
    public int AtrPeriod { get; init; } = 14;

    // ── Lọc sideway ──
    public int AdxPeriod { get; init; } = 14;
    public double AdxMin { get; init; } = 20;          // ADX dưới mức này = không có xu hướng → không vào lệnh
    public int ChopPeriod { get; init; } = 14;
    public double ChopMax { get; init; } = 61.8;       // Choppiness trên mức này = đi ngang → không vào lệnh
    public int VolumePeriod { get; init; } = 20;
    public double MinVolumeRatio { get; init; } = 1.0; // volume nến tín hiệu phải ≥ trung bình
    public int BbPeriod { get; init; } = 20;
    public double BbK { get; init; } = 2;

    // ── TP/SL theo thị trường ──
    public int SwingLookback { get; init; } = 10;      // SL đặt sau đáy/đỉnh của N nến gần nhất
    public int RangeLookback { get; init; } = 48;      // kháng cự/hỗ trợ = đỉnh/đáy của M nến trước đó
    public double SlAtrBuffer { get; init; } = 0.2;    // thêm khoảng đệm 0.2 × ATR sau đáy/đỉnh
    public double SlMinAtr { get; init; } = 0.5;       // SL không gần hơn 0.5 × ATR (tránh bị quét bởi nhiễu)
    public double SlMaxAtr { get; init; } = 2.0;       // SL không xa hơn 2 × ATR (tránh lỗ quá lớn)
    public double TargetRMin { get; init; } = 1.3;     // TP = rủi ro × R; R tăng dần theo ADX: ADX = AdxMin → TargetRMin
    public double TargetRMax { get; init; } = 2.5;     //                                      ADX ≥ 40      → TargetRMax
    public double MinRR { get; init; } = 1.2;          // R:R thực tế thấp hơn mức này (vướng kháng cự) → bỏ lệnh
    public double MinTpFeeMultiple { get; init; } = 2; // TP phải ≥ 2 lần phí 2 chiều, không thì lãi không bù nổi phí

    public double FeePct { get; init; } = 0.001;       // 0.1% mỗi chiều (Spot); Futures taker ~0.05%

    // ── Điểm vào lệnh ──
    /// <summary>
    /// Classic : bản cũ — đủ 10 điều kiện trên ĐÚNG nến MACD cắt.
    /// Window  : chỉ báo chia vai trò; điểm vào = MACD cắt trong SignalWindow nến gần nhất.
    /// Pullback: chỉ báo chia vai trò; điểm vào = giá hồi về EMA nhanh rồi bật lại theo xu hướng.
    /// Combo   : Window HOẶC Pullback.
    /// </summary>
    public string EntryMode { get; init; } = EntryModes.Combo;
    public int SignalWindow { get; init; } = 3;        // MACD cắt trong 3 nến gần nhất vẫn tính
    public int PullbackLookback { get; init; } = 3;    // giá chạm EMA nhanh trong 3 nến gần nhất
    public int CooldownBars { get; init; } = 3;        // đóng lệnh xong nghỉ 3 nến mới vào lệnh mới

    // ── Breakout: phá đỉnh/đáy N nến khi thị trường có xu hướng ──
    public int BreakoutLookback { get; init; } = 20;
    public double BreakoutRsiMax { get; init; } = 80;  // Long phá đỉnh nhưng RSI ≥ 80 = đuổi giá quá xa → bỏ

    // ── MeanRev: thị trường đi ngang → mua chạm dải Bollinger dưới / bán chạm dải trên, chốt ở đường giữa ──
    public double MeanRevRsiLong { get; init; } = 35;  // Long khi RSI < 35
    public double MeanRevRsiShort { get; init; } = 65; // Short khi RSI > 65

    /// <summary>
    /// false (mặc định): lệnh chỉ đóng khi chạm TP hoặc SL.
    /// true: thoát sớm thêm khi MACD cắt ngược chiều / giá đóng cửa vượt ngược EMA chậm.
    /// </summary>
    public bool EarlyExit { get; init; } = false;

    // ── Trend: bám xu hướng nhiều tuần, đánh 2 chiều ──
    /// <summary>Các khung động lượng (ngày), điểm xu hướng = trung bình của cả 4 để không phụ thuộc một tham số.</summary>
    public static readonly double[] TrendDays = [14, 30, 60, 90];
    public const double TrendVolDays = 30;              // cửa sổ đo biến động (EWMA)
    public double TrendEntry { get; init; } = 0.5;      // vào lệnh khi |điểm| ≥ mức này (điểm từ −1 đến +1)
    public double TrendExit { get; init; } = 0;         // thoát khi điểm tụt về mức này (0 = xu hướng đảo dấu)
    public double TrendSlAtr { get; init; } = 8;        // SL rộng: chỉ để chặn cú sập, không để nhiễu quét
    public double TrendTpR { get; init; } = 6;          // TP rất xa: thoát chủ yếu bằng điểm xu hướng
    /// <summary>Coin biến động hơn mức này/năm thì tiền vào lệnh giảm tương ứng, để mỗi coin góp rủi ro ngang nhau.</summary>
    public double TrendVolTarget { get; init; } = 0.5;

    public static StrategySettings Trend(double feePct) => new() { Name = "Trend", FeePct = feePct, EntryMode = EntryModes.Trend };

    // ── Momentum: đánh ngắn hạn theo cú bứt mạnh cùng chiều xu hướng lớn ──
    public const double BurstHours = 12;                // đo cú bứt trong 12 giờ gần nhất
    public const double BurstVolDays = 7;
    public double BurstMin { get; init; } = 2;          // cú bứt phải ≥ 2 lần độ lệch chuẩn của 12 giờ
    public double MomentumTrendMin { get; init; } = 0.3; // điểm xu hướng tối thiểu cùng chiều
    public double HoldHours { get; init; } = 24;        // giữ 24 giờ kể từ cú bứt gần nhất rồi thoát
    public double MomentumSlAtr { get; init; } = 5;
    public double MomentumTpR { get; init; } = 6;

    public static StrategySettings Momentum(double feePct) => new() { Name = "Momentum", FeePct = feePct, EntryMode = EntryModes.Momentum };

    /// <summary>Các chế độ dùng điểm xu hướng 14/30/60/90 ngày (cần ít nhất 90 ngày nến, chỉnh tiền theo biến động).</summary>
    public bool UsesTrendScore => EntryMode is EntryModes.Trend or EntryModes.Momentum;

    /// <summary>Lướt sóng ngắn trên nến nhỏ (1m-5m): chỉ báo nhanh hơn, TP/SL sát hơn.</summary>
    public static StrategySettings Scalp(double feePct) => new()
    {
        Name = "Scalp",
        FastEma = 21, SlowEma = 50,
        MacdFast = 8, MacdSlow = 21, MacdSignal = 5,
        RsiPeriod = 9,
        SwingLookback = 6, RangeLookback = 36,
        SlAtrBuffer = 0.15, SlMinAtr = 0.6, SlMaxAtr = 1.8,
        TargetRMin = 1.1, TargetRMax = 1.8, MinRR = 1.0,
        // Volume 5m rất lệch (vài nến đột biến kéo trung bình lên), so với trung bình gốc thì đa số nến "dưới TB":
        // chỉ loại nến volume thấp hẳn (< 0.8× TB) thay vì đòi ≥ TB.
        MinVolumeRatio = 0.8,
        // Backtest 17 ngày 5m (OKX + Binance): Combo có lợi thế trước phí (+1.3% / +3.1%, ~100 lệnh) nhưng phí taker
        // ăn hết vì sóng 5m nhỏ. Chỉ nhận lệnh có TP ≥ 4× phí 2 chiều thì mới dương sau phí (+0.17% / +0.42%, ~15 lệnh).
        EntryMode = EntryModes.Combo,
        MinTpFeeMultiple = 4,
        FeePct = feePct,
    };

    /// <summary>
    /// Giữ lệnh dài hơn trên nến 15m trở lên. Backtest 15m: Combo (−6.81%) kém Classic (−3.82%) nên giữ Classic.
    /// </summary>
    public static StrategySettings Swing(double feePct) => new() { FeePct = feePct, EntryMode = EntryModes.Classic };
}

public static class EntryModes
{
    public const string Classic = "Classic", Window = "Window", Pullback = "Pullback", Combo = "Combo";

    /// <summary>Phá đỉnh/đáy BreakoutLookback nến khi có xu hướng.</summary>
    public const string Breakout = "Breakout";
    /// <summary>Chỉ đánh lúc sideway: chạm dải Bollinger + RSI cực trị, chốt ở đường giữa.</summary>
    public const string MeanRev = "MeanRev";
    /// <summary>Có xu hướng → Combo (MACD/pullback); sideway → MeanRev.</summary>
    public const string Hybrid = "Hybrid";
    /// <summary>Có xu hướng → Breakout; sideway → MeanRev.</summary>
    public const string HybridBreakout = "HybridBreakout";

    /// <summary>Bám xu hướng nhiều tuần theo điểm động lượng 14/30/60/90 ngày, thoát khi xu hướng đảo dấu.</summary>
    public const string Trend = "Trend";

    /// <summary>Ngắn hạn: giá bứt mạnh trong 12 giờ cùng chiều xu hướng lớn → vào theo, giữ khoảng 24 giờ.</summary>
    public const string Momentum = "Momentum";

    public static readonly string[] All = [Classic, Combo, Breakout, MeanRev, Hybrid, HybridBreakout, Trend, Momentum];
}

public enum Side { Long, Short }

public enum SignalType { None, Open, Close }

/// <summary>
/// Kế hoạch lệnh: SL/TP tính từ cấu trúc giá + độ mạnh xu hướng, kèm lời giải thích vì sao đặt ở đó.
/// </summary>
public sealed record TradePlan(
    Side Side,
    double Entry,
    double StopLoss,
    double TakeProfit,
    double RiskReward,
    double TargetR,       // mục tiêu R chọn theo ADX (trước khi bị kháng cự cắt ngắn)
    string SlBasis,
    string TpBasis,
    double? Obstacle);    // kháng cự (Long) / hỗ trợ (Short) chặn trước mục tiêu, nếu có

/// <summary>
/// Tín hiệu. Open: Price = giá vào, kèm TakeProfit/StopLoss.
/// Close: Price = giá thoát (giá TP/SL nếu chạm — Hit = "TP"/"SL", ngược lại là giá đóng cửa).
/// </summary>
public sealed record Signal(
    SignalType Type,
    Side Side,
    string Reason,
    double Price = double.NaN,
    double TakeProfit = double.NaN,
    double StopLoss = double.NaN,
    string? Hit = null,
    IndicatorSnapshot? Context = null,   // chỉ báo tại nến ra tín hiệu (để giải thích lý do vào lệnh)
    TradePlan? Plan = null,
    double SizeFactor = 1)               // nhân với tiền mỗi lệnh (Trend: coin biến động mạnh thì vào ít hơn)
{
    public static readonly Signal None = new(SignalType.None, Side.Long, "");

    /// <summary>Đóng do chạm TP/SL (lệnh chờ, khớp đúng giá) chứ không phải thoát sớm.</summary>
    public bool HitTarget => Hit is not null;

    /// <summary>Kết quả của tín hiệu đóng: "TP", "SL" hoặc "THOÁT".</summary>
    public string Outcome => Hit ?? "THOÁT";
}

/// <summary>
/// Chiến lược 2 chiều, mỗi lúc tối đa 1 lệnh:
///  LONG  khi MACD histogram cắt lên 0, giá &gt; EMA chậm, EMA nhanh &gt; EMA chậm, RSI chưa quá mua.
///  SHORT đối xứng.
///  Lọc sideway: chỉ vào lệnh khi ADX ≥ AdxMin (có xu hướng), Choppiness ≤ ChopMax (không đi ngang),
///  +DI/−DI cùng chiều lệnh và volume ≥ trung bình.
///  SL đặt sau đáy/đỉnh gần nhất (+ đệm ATR), TP = rủi ro × R với R tăng theo ADX, cắt ngắn trước kháng cự/hỗ trợ.
///  R:R thực tế quá thấp hoặc TP không bù nổi phí → bỏ lệnh.
///  Lệnh chạy cho tới khi chạm SL hoặc TP — real-time kiểm tra ngay trong nến (CheckTargets).
/// Tín hiệu VÀO lệnh chỉ đánh giá trên nến ĐÃ ĐÓNG để không "vẽ lại".
/// </summary>
public sealed class MacdTrendStrategy(StrategySettings s)
{
    public StrategySettings Settings => s;
    public Side? Position { get; private set; }        // null = không có lệnh
    public bool InPosition => Position is not null;
    public double EntryPrice { get; private set; }
    public DateTimeOffset EntryTime { get; private set; }
    public double TakeProfit { get; private set; }
    public double StopLoss { get; private set; }

    /// <summary>Đánh giá nến ĐÃ ĐÓNG và cập nhật trạng thái vị thế. Trả về 0-2 tín hiệu (đóng rồi mở).</summary>
    public IReadOnlyList<Signal> Evaluate(IndicatorSnapshot x) => Step(x, commit: true);

    /// <summary>
    /// "Dự báo": tín hiệu sẽ ra nếu nến đang chạy kết thúc ở giá hiện tại. Không đổi trạng thái.
    /// </summary>
    public IReadOnlyList<Signal> Preview(IndicatorSnapshot x) => Step(x, commit: false);

    /// <summary>Thị trường đang đi ngang (không nên vào lệnh) hay có xu hướng.</summary>
    public (bool Sideway, string Label) Regime(IndicatorSnapshot x)
    {
        if (s.UsesTrendScore)
            return double.IsNaN(x.TrendScore) ? (false, "Chưa đủ 90 ngày dữ liệu để tính xu hướng")
                : IsSideway(x, s) ? (true, $"CHƯA RÕ XU HƯỚNG (điểm {x.TrendScore:+0.00;-0.00}): không mở lệnh mới")
                : (false, $"XU HƯỚNG {(x.TrendScore > 0 ? "TĂNG" : "GIẢM")} (điểm {x.TrendScore:+0.00;-0.00})");
        if (double.IsNaN(x.Adx) || double.IsNaN(x.Chop)) return (false, "Đang tính chỉ báo…");
        bool sideway = IsSideway(x, s);
        if (sideway)
            return (true, EffectiveMode(x, s) == EntryModes.MeanRev
                ? $"SIDEWAY (ADX {x.Adx:F0}, CHOP {x.Chop:F0}): đánh trong biên Bollinger"
                : $"SIDEWAY (ADX {x.Adx:F0}, CHOP {x.Chop:F0}): bỏ qua mua bán");
        string strength = x.Adx >= 40 ? "rất mạnh" : x.Adx >= 30 ? "mạnh" : "vừa";
        return (false, $"XU HƯỚNG {(x.PlusDi >= x.MinusDi ? "TĂNG" : "GIẢM")} {strength} (ADX {x.Adx:F0}, CHOP {x.Chop:F0})");
    }

    /// <summary>
    /// Tính SL/TP cho lệnh nếu vào tại giá đóng cửa của <paramref name="x"/>:
    ///  SL: sau đáy (Long) / đỉnh (Short) của SwingLookback nến gần nhất + đệm ATR, giới hạn trong [SlMinAtr, SlMaxAtr] × ATR.
    ///  TP: rủi ro × R, R tăng theo ADX (xu hướng càng mạnh càng để lệnh chạy xa).
    ///      Nếu có kháng cự/hỗ trợ trước mục tiêu → đặt TP ngay trước mức đó.
    /// </summary>
    public TradePlan Plan(Side side, IndicatorSnapshot x)
    {
        if (s.UsesTrendScore) return TrendPlan(side, x);
        if (EffectiveMode(x, s) == EntryModes.MeanRev) return MeanRevPlan(side, x);

        int dir = side == Side.Long ? 1 : -1;
        double entry = x.Close, atr = x.Atr;
        var (risk, sl, slBasis) = StructureStop(side, x);

        // ── TP theo độ mạnh xu hướng ──
        double strength = Math.Clamp((x.Adx - s.AdxMin) / (40 - s.AdxMin), 0, 1);
        double targetR = s.TargetRMin + (s.TargetRMax - s.TargetRMin) * strength;
        double tp = entry + dir * risk * targetR;
        string tpBasis = $"ADX {x.Adx:F0} (xu hướng {(x.Adx >= 40 ? "rất mạnh" : x.Adx >= 30 ? "mạnh" : "vừa")}) → " +
                         $"mục tiêu {targetR:0.0#} lần rủi ro";

        // ── Kháng cự / hỗ trợ chặn đường ──
        double level = side == Side.Long ? x.RangeHigh : x.RangeLow;
        double? obstacle = null;
        if (dir * (level - entry) > 0.1 * atr && dir * (tp - level) > 0)
        {
            obstacle = level;
            tp = level - dir * 0.1 * atr;
            tpBasis += $", nhưng {(side == Side.Long ? "kháng cự" : "hỗ trợ")} {level:N2} " +
                       $"({(side == Side.Long ? "đỉnh" : "đáy")} {s.RangeLookback} nến trước) nằm chắn trước, " +
                       $"nên TP đặt ngay {(side == Side.Long ? "dưới" : "trên")} mức đó vì giá dễ bị đẩy ngược tại đây";
        }
        else if (dir * (level - entry) <= 0.1 * atr)
            tpBasis += $", và giá đang vượt {(side == Side.Long ? "đỉnh" : "đáy")} {s.RangeLookback} nến nên phía trước không có " +
                       $"{(side == Side.Long ? "kháng cự" : "hỗ trợ")} gần";

        double rr = dir * (tp - entry) / risk;
        return new TradePlan(side, entry, sl, tp, rr, targetR, slBasis, tpBasis, obstacle);
    }

    /// <summary>SL sau đáy (Long) / đỉnh (Short) SwingLookback nến gần nhất + đệm ATR, giới hạn [SlMinAtr, SlMaxAtr] × ATR.</summary>
    private (double Risk, double StopLoss, string Basis) StructureStop(Side side, IndicatorSnapshot x)
    {
        int dir = side == Side.Long ? 1 : -1;
        double entry = x.Close, atr = x.Atr;
        string low = side == Side.Long ? "đáy" : "đỉnh";
        double swing = side == Side.Long ? x.SwingLow : x.SwingHigh;
        double risk = dir * (entry - swing) + s.SlAtrBuffer * atr;
        string basis;
        if (risk < s.SlMinAtr * atr)
        {
            risk = s.SlMinAtr * atr;
            basis = $"{low} {s.SwingLookback} nến gần nhất ({swing:N2}) quá sát giá vào, nên nới SL ra tối thiểu {s.SlMinAtr:0.##} × ATR " +
                    "để không bị nhiễu quét";
        }
        else if (risk > s.SlMaxAtr * atr)
        {
            risk = s.SlMaxAtr * atr;
            basis = $"{low} {s.SwingLookback} nến gần nhất ({swing:N2}) quá xa, nên giới hạn SL ở {s.SlMaxAtr:0.##} × ATR " +
                    "để lỗ không quá lớn";
        }
        else
            basis = $"đặt {(side == Side.Long ? "dưới" : "trên")} {low} {s.SwingLookback} nến gần nhất ({swing:N2}) " +
                    $"thêm {s.SlAtrBuffer:0.##} × ATR đệm: nếu giá phá qua {low} này thì nhịp {(side == Side.Long ? "tăng" : "giảm")} " +
                    "đã hỏng, nên cắt lỗ";
        return (risk, entry - dir * risk, basis);
    }

    /// <summary>
    /// MeanRev: SL như trên (sau đáy/đỉnh vừa tạo khi chạm dải Bollinger), TP = đường giữa Bollinger —
    /// trong thị trường đi ngang giá hay quay về trung bình, không kỳ vọng chạy xa hơn.
    /// </summary>
    private TradePlan MeanRevPlan(Side side, IndicatorSnapshot x)
    {
        int dir = side == Side.Long ? 1 : -1;
        var (risk, sl, slBasis) = StructureStop(side, x);
        double tp = x.BbMid;
        string tpBasis = $"đường giữa Bollinger {s.BbPeriod} nến ({tp:N2}): thị trường đang đi ngang nên chỉ kỳ vọng giá " +
                         $"quay về trung bình, không đặt mục tiêu xa hơn";
        double rr = dir * (tp - x.Close) / risk;
        return new TradePlan(side, x.Close, sl, tp, rr, rr, slBasis, tpBasis, null);
    }

    private TradePlan TrendPlan(Side side, IndicatorSnapshot x)
    {
        int dir = side == Side.Long ? 1 : -1;
        bool burst = s.EntryMode == EntryModes.Momentum;
        double slAtr = burst ? s.MomentumSlAtr : s.TrendSlAtr, tpR = burst ? s.MomentumTpR : s.TrendTpR;
        double risk = Math.Min(slAtr * x.Atr, 0.5 * x.Close);
        double tp = Math.Max(x.Close + dir * risk * tpR, 0.05 * x.Close); // Short: giá không thể xuống dưới 0
        string exit = burst ? $"hết {s.HoldHours:0} giờ kể từ cú bứt gần nhất" : "xu hướng đảo chiều";
        return new TradePlan(side, x.Close, x.Close - dir * risk, tp, Math.Abs(tp - x.Close) / risk, tpR,
            $"cách giá vào {slAtr:0.#} × ATR: đặt rộng để không bị nhiễu quét; bình thường lệnh thoát khi {exit}",
            $"mục tiêu xa {tpR:0.#} lần rủi ro để lệnh thắng được chạy; phần lớn lệnh thoát trước đó khi {exit}",
            null);
    }

    /// <summary>Không nên mở lệnh: ADX/CHOP báo đi ngang, hoặc với Trend là điểm xu hướng còn yếu.</summary>
    public static bool IsSideway(IndicatorSnapshot x, StrategySettings s) =>
        s.UsesTrendScore ? Math.Abs(x.TrendScore) < (s.EntryMode == EntryModes.Trend ? s.TrendEntry : s.MomentumTrendMin) : x.Adx < s.AdxMin || x.Chop > s.ChopMax;

    /// <summary>
    /// Chế độ thực sự dùng ở nến này: Hybrid = Combo khi có xu hướng / MeanRev khi sideway;
    /// HybridBreakout = Breakout khi có xu hướng / MeanRev khi sideway; còn lại giữ nguyên.
    /// </summary>
    public static string EffectiveMode(IndicatorSnapshot x, StrategySettings s) => s.EntryMode switch
    {
        EntryModes.Hybrid => IsSideway(x, s) ? EntryModes.MeanRev : EntryModes.Combo,
        EntryModes.HybridBreakout => IsSideway(x, s) ? EntryModes.MeanRev : EntryModes.Breakout,
        _ => s.EntryMode,
    };

    /// <summary>Từng điều kiện LONG và đã thỏa hay chưa (để hiển thị trên chart).</summary>
    public IReadOnlyList<(string Name, bool Ok)> LongConditions(IndicatorSnapshot x) => Conditions(Side.Long, x);

    /// <summary>Từng điều kiện SHORT, đối xứng với LONG.</summary>
    public IReadOnlyList<(string Name, bool Ok)> ShortConditions(IndicatorSnapshot x) => Conditions(Side.Short, x);

    /// <summary>
    /// Điểm vào theo chế độ đang dùng (null nếu chưa có). Dùng chung cho chiến lược và ghi chú lệnh.
    ///  MACD: histogram cắt qua 0 trong SignalWindow nến gần nhất và vẫn còn cùng phía.
    ///  Pullback: trong PullbackLookback nến gần nhất giá đã hồi chạm EMA nhanh, nến này bật lại:
    ///            đóng cửa vượt EMA nhanh, nến cùng màu xu hướng, vượt đỉnh (Long) / đáy (Short) nến trước.
    /// </summary>
    public static string? Trigger(Side side, IndicatorSnapshot x, StrategySettings s)
    {
        bool isLong = side == Side.Long;
        string mode = EffectiveMode(x, s);
        if (mode == EntryModes.Trend)
            return (isLong ? x.TrendScore >= s.TrendEntry : x.TrendScore <= -s.TrendEntry)
                ? $"Điểm xu hướng {x.TrendScore:+0.00;-0.00} (trung bình động lượng 14/30/60/90 ngày, thang −1 đến +1)"
                : null;
        if (mode == EntryModes.Momentum)
            return (isLong ? x.Burst >= s.BurstMin && x.TrendScore >= s.MomentumTrendMin
                           : x.Burst <= -s.BurstMin && x.TrendScore <= -s.MomentumTrendMin)
                ? $"Giá bứt {(isLong ? "lên" : "xuống")} {Math.Abs(x.Burst):0.0} lần biến động thường trong {StrategySettings.BurstHours:0} giờ, " +
                  $"cùng chiều xu hướng lớn (điểm {x.TrendScore:+0.00;-0.00})"
                : null;
        if (mode == EntryModes.Breakout)
        {
            double level = isLong ? x.DonHigh : x.DonLow;
            return (isLong ? x.Close > level : x.Close < level)
                ? $"Phá {(isLong ? "đỉnh" : "đáy")} {s.BreakoutLookback} nến ({level:N2}): nến đóng cửa {x.Close:N2} " +
                  $"{(isLong ? "trên" : "dưới")} mức đó, lực {(isLong ? "mua" : "bán")} đủ mạnh để mở rộng xu hướng"
                : null;
        }
        if (mode == EntryModes.MeanRev)
        {
            bool reject = isLong
                ? x.Low <= x.BbLower && x.Close > x.BbLower
                : x.High >= x.BbUpper && x.Close < x.BbUpper;
            return reject
                ? $"Giá chạm dải Bollinger {(isLong ? "dưới" : "trên")} ({(isLong ? x.BbLower : x.BbUpper):N2}) rồi đóng cửa " +
                  $"quay lại trong dải: bị từ chối ở biên của vùng đi ngang"
                : null;
        }
        if (mode is EntryModes.Window or EntryModes.Combo)
        {
            int since = isLong ? x.BarsSinceCrossUp : x.BarsSinceCrossDown;
            if (since < s.SignalWindow && (isLong ? x.Hist > 0 : x.Hist < 0))
                return since == 0
                    ? $"MACD vừa cắt {(isLong ? "lên" : "xuống")} 0 ngay nến này"
                    : $"MACD cắt {(isLong ? "lên" : "xuống")} 0 cách đây {since} nến, histogram vẫn {(isLong ? "dương" : "âm")}";
        }
        if (mode is EntryModes.Pullback or EntryModes.Combo)
        {
            int touch = isLong ? x.BarsSinceTouchLong : x.BarsSinceTouchShort;
            bool bounce = isLong
                ? x.Close > x.EmaFast && x.Close > x.Open && x.Close > x.PrevHigh
                : x.Close < x.EmaFast && x.Close < x.Open && x.Close < x.PrevLow;
            if (touch < s.PullbackLookback && bounce)
                return isLong
                    ? $"Pullback: giá hồi chạm EMA{s.FastEma} {(touch == 0 ? "ngay nến này" : $"cách đây {touch} nến")} rồi bật lên, " +
                      "nến tăng đóng cửa vượt đỉnh nến trước"
                    : $"Pullback: giá hồi chạm EMA{s.FastEma} {(touch == 0 ? "ngay nến này" : $"cách đây {touch} nến")} rồi bị đẩy xuống, " +
                      "nến giảm đóng cửa thủng đáy nến trước";
        }
        return null;
    }

    /// <summary>Danh sách điều kiện của chế độ đang dùng ở nến này (công khai để ghi chú lệnh dùng lại).</summary>
    public List<(string Name, bool Ok)> Conditions(Side side, IndicatorSnapshot x) => EffectiveMode(x, s) switch
    {
        EntryModes.Trend =>
        [
            ("Đủ 90 ngày dữ liệu", !double.IsNaN(x.TrendScore)),
            ($"Điểm xu hướng {(side == Side.Long ? $"≥ +{s.TrendEntry:0.0#}" : $"≤ −{s.TrendEntry:0.0#}")}", Trigger(side, x, s) is not null),
        ],
        EntryModes.Momentum =>
        [
            ($"Xu hướng lớn {(side == Side.Long ? $"tăng (điểm ≥ +{s.MomentumTrendMin:0.0#})" : $"giảm (điểm ≤ −{s.MomentumTrendMin:0.0#})")}",
                side == Side.Long ? x.TrendScore >= s.MomentumTrendMin : x.TrendScore <= -s.MomentumTrendMin),
            ($"Bứt {(side == Side.Long ? "lên" : "xuống")} ≥ {s.BurstMin:0.#}× biến động {StrategySettings.BurstHours:0} giờ",
                side == Side.Long ? x.Burst >= s.BurstMin : x.Burst <= -s.BurstMin),
        ],
        EntryModes.Classic => ClassicConditions(side, x),
        EntryModes.MeanRev => MeanRevConditions(side, x),
        EntryModes.Breakout => BreakoutConditions(side, x),
        _ => RoleConditions(side, x),
    };

    /// <summary>R:R và TP đủ bù phí — dùng chung cho mọi chế độ.</summary>
    private List<(string Name, bool Ok)> WorthConditions(Side side, IndicatorSnapshot x)
    {
        var plan = x.IsReady ? Plan(side, x) : null;
        double tpPct = plan is null ? 0 : Math.Abs(plan.TakeProfit / plan.Entry - 1);
        return
        [
            ($"R:R ≥ {s.MinRR:0.0#}", plan is not null && plan.RiskReward >= s.MinRR),
            ($"TP ≥ {s.MinTpFeeMultiple:0.#}× phí", tpPct >= s.MinTpFeeMultiple * 2 * s.FeePct),
        ];
    }

    /// <summary>Breakout: có xu hướng → đúng chiều EMA → phá đỉnh/đáy N nến → chưa đuổi giá quá xa (RSI) → đáng vào.</summary>
    private List<(string Name, bool Ok)> BreakoutConditions(Side side, IndicatorSnapshot x)
    {
        bool isLong = side == Side.Long;
        return
        [
            ($"Có xu hướng (ADX ≥ {s.AdxMin:F0}, CHOP ≤ {s.ChopMax:0.#})", !IsSideway(x, s)),
            ($"Xu hướng {(isLong ? "tăng" : "giảm")}: EMA{s.FastEma} {(isLong ? ">" : "<")} EMA{s.SlowEma}",
                isLong ? x.EmaFast > x.EmaSlow : x.EmaFast < x.EmaSlow),
            ($"Phá {(isLong ? "đỉnh" : "đáy")} {s.BreakoutLookback} nến", Trigger(side, x, s) is not null),
            (isLong ? $"RSI < {s.BreakoutRsiMax:F0}" : $"RSI > {100 - s.BreakoutRsiMax:F0}",
                isLong ? x.Rsi < s.BreakoutRsiMax : x.Rsi > 100 - s.BreakoutRsiMax),
            .. WorthConditions(side, x),
        ];
    }

    /// <summary>MeanRev: chỉ khi đi ngang → chạm biên Bollinger rồi bị từ chối → RSI quá mua/bán → đáng vào.</summary>
    private List<(string Name, bool Ok)> MeanRevConditions(Side side, IndicatorSnapshot x)
    {
        bool isLong = side == Side.Long;
        return
        [
            ($"Đi ngang (ADX < {s.AdxMin:F0} hoặc CHOP > {s.ChopMax:0.#})", IsSideway(x, s)),
            ($"Chạm dải Bollinger {(isLong ? "dưới" : "trên")} rồi quay vào", Trigger(side, x, s) is not null),
            (isLong ? $"RSI < {s.MeanRevRsiLong:F0} (quá bán)" : $"RSI > {s.MeanRevRsiShort:F0} (quá mua)",
                isLong ? x.Rsi < s.MeanRevRsiLong : x.Rsi > s.MeanRevRsiShort),
            .. WorthConditions(side, x),
        ];
    }

    /// <summary>
    /// Mỗi nhóm chỉ báo một vai trò, không lặp nhau:
    ///  1. Có nên giao dịch: ADX + CHOP (lọc sideway)
    ///  2. Đánh chiều nào: EMA nhanh/chậm
    ///  3. Vào lúc nào: Trigger() — có cửa sổ vài nến, không bắt buộc đúng một nến
    ///  4. Chưa quá mua/bán: RSI
    ///  5-6. Có đáng vào không: R:R và TP đủ bù phí
    /// Volume và +DI/−DI không còn bắt buộc (trùng vai trò / quá nhiễu ở nến nhỏ), chỉ ghi vào ghi chú để tham khảo.
    /// </summary>
    private List<(string Name, bool Ok)> RoleConditions(Side side, IndicatorSnapshot x)
    {
        bool isLong = side == Side.Long;
        var plan = x.IsReady ? Plan(side, x) : null;
        double tpPct = plan is null ? 0 : Math.Abs(plan.TakeProfit / plan.Entry - 1);
        string triggerName = EffectiveMode(x, s) switch
        {
            EntryModes.Window => $"MACD cắt {(isLong ? "lên" : "xuống")} ≤ {s.SignalWindow} nến",
            EntryModes.Pullback => $"Pullback EMA{s.FastEma}",
            _ => $"Điểm vào: MACD ≤ {s.SignalWindow} nến / pullback EMA{s.FastEma}",
        };
        return
        [
            ($"Có xu hướng (ADX ≥ {s.AdxMin:F0}, CHOP ≤ {s.ChopMax:0.#})", x.Adx >= s.AdxMin && x.Chop <= s.ChopMax),
            ($"Xu hướng {(isLong ? "tăng" : "giảm")}: EMA{s.FastEma} {(isLong ? ">" : "<")} EMA{s.SlowEma}, giá {(isLong ? "trên" : "dưới")} EMA{s.SlowEma}",
                isLong ? x.EmaFast > x.EmaSlow && x.Close > x.EmaSlow : x.EmaFast < x.EmaSlow && x.Close < x.EmaSlow),
            (triggerName, Trigger(side, x, s) is not null),
            (isLong ? $"RSI < {s.RsiOverbought:F0}" : $"RSI > {s.RsiOversold:F0}",
                isLong ? x.Rsi < s.RsiOverbought : x.Rsi > s.RsiOversold),
            ($"R:R ≥ {s.MinRR:0.0#}", plan is not null && plan.RiskReward >= s.MinRR),
            ($"TP ≥ {s.MinTpFeeMultiple:0.#}× phí", tpPct >= s.MinTpFeeMultiple * 2 * s.FeePct),
        ];
    }

    /// <summary>Bản cũ: đủ 10 điều kiện trên đúng nến MACD cắt (giữ lại để so sánh).</summary>
    private List<(string Name, bool Ok)> ClassicConditions(Side side, IndicatorSnapshot x)
    {
        bool isLong = side == Side.Long;
        var plan = x.IsReady ? Plan(side, x) : null;
        double tpPct = plan is null ? 0 : Math.Abs(plan.TakeProfit / plan.Entry - 1);
        return
        [
            (isLong ? "MACD cắt lên" : "MACD cắt xuống", isLong ? x.PrevHist <= 0 && x.Hist > 0 : x.PrevHist >= 0 && x.Hist < 0),
            ($"Giá {(isLong ? ">" : "<")} EMA{s.SlowEma}", isLong ? x.Close > x.EmaSlow : x.Close < x.EmaSlow),
            ($"EMA{s.FastEma} {(isLong ? ">" : "<")} EMA{s.SlowEma}", isLong ? x.EmaFast > x.EmaSlow : x.EmaFast < x.EmaSlow),
            (isLong ? $"RSI < {s.RsiOverbought:F0}" : $"RSI > {s.RsiOversold:F0}",
                isLong ? x.Rsi < s.RsiOverbought : x.Rsi > s.RsiOversold),
            ($"Có xu hướng: ADX ≥ {s.AdxMin:F0}", x.Adx >= s.AdxMin),
            ($"Không đi ngang: CHOP ≤ {s.ChopMax:0.#}", x.Chop <= s.ChopMax),
            (isLong ? "+DI > −DI" : "−DI > +DI", isLong ? x.PlusDi > x.MinusDi : x.MinusDi > x.PlusDi),
            ($"Volume ≥ {s.MinVolumeRatio:0.#}× TB", x.VolumeRatio >= s.MinVolumeRatio),
            ($"R:R ≥ {s.MinRR:0.0#}", plan is not null && plan.RiskReward >= s.MinRR),
            ($"TP ≥ {s.MinTpFeeMultiple:0.#}× phí", tpPct >= s.MinTpFeeMultiple * 2 * s.FeePct),
        ];
    }

    /// <summary>Số nến đã đóng kể từ lần đóng lệnh gần nhất (để nghỉ CooldownBars nến).</summary>
    private int _barsSinceExit = int.MaxValue / 2;
    private DateTimeOffset _lastTrigger;   // Momentum: cú bứt cùng chiều gần nhất; có cú mới thì giữ tiếp

    private List<Signal> Step(IndicatorSnapshot x, bool commit)
    {
        var signals = new List<Signal>(2);
        if (!x.IsReady) return signals;
        int barsSinceExit = _barsSinceExit + 1; // nến đang xét
        if (commit) _barsSinceExit = barsSinceExit;
        if (commit && Position is { } held && s.EntryMode == EntryModes.Momentum && Trigger(held, x, s) is not null) _lastTrigger = x.Time;

        bool flat = Position is null, timedOut = false;
        if (Position is { } side && CheckExit(x, side) is { } exit)
        {
            signals.Add(exit);
            flat = true;
            timedOut = !exit.HitTarget;
            if (commit) Position = null;
            barsSinceExit = 0;
            if (commit) _barsSinceExit = 0;
        }
        if (!flat) return signals;
        // Vừa đóng lệnh: nghỉ vài nến, tránh vào lại liên tục trong cùng một nhịp giá
        // (Classic giữ nguyên hành vi cũ để so sánh công bằng)
        if (s.EntryMode == EntryModes.Momentum && timedOut) barsSinceExit = int.MaxValue; // bứt ngược chiều: đảo lệnh ngay
        if (s.EntryMode != EntryModes.Classic && barsSinceExit <= s.CooldownBars) return signals;

        Side? open =
            LongConditions(x).All(c => c.Ok) ? Side.Long :
            ShortConditions(x).All(c => c.Ok) ? Side.Short :
            null;
        if (open is not { } o) return signals;

        var plan = Plan(o, x);
        if (commit)
        {
            Position = o;
            EntryPrice = x.Close;
            EntryTime = _lastTrigger = x.Time;
            StopLoss = plan.StopLoss;
            TakeProfit = plan.TakeProfit;
        }
        string trigger = s.EntryMode == EntryModes.Classic
            ? (o == Side.Long ? "MACD cắt lên" : "MACD cắt xuống")
            : Trigger(o, x, s) ?? "";
        bool trend = s.UsesTrendScore;
        string reason = trend ? trigger :
                        $"{trigger}; xu hướng {(o == Side.Long ? "tăng" : "giảm")} (ADX {x.Adx:F0}), " +
                        $"RSI {x.Rsi:F1}, R:R 1:{plan.RiskReward:0.0#}";
        signals.Add(new Signal(SignalType.Open, o, reason, x.Close, plan.TakeProfit, plan.StopLoss, Context: x, Plan: plan,
            SizeFactor: trend ? Math.Clamp(s.TrendVolTarget / x.AnnualVol, 0.2, 1) : 1));
        return signals;
    }

    /// <summary>
    /// Kiểm tra TP/SL ngay trong nến đang chạy (real-time, không chờ đóng nến).
    /// <paramref name="high"/>/<paramref name="low"/> = đỉnh/đáy của nến đang chạy tính đến lúc này.
    /// Chạm thì đóng lệnh luôn và trả về tín hiệu đóng.
    /// </summary>
    public Signal? CheckTargets(double high, double low)
    {
        if (Position is not { } side || TargetHit(side, high, low) is not { } exit) return null;
        Position = null;
        _barsSinceExit = -1; // lúc nến này đóng sẽ thành 0 → bắt đầu tính thời gian nghỉ
        return exit;
    }

    private Signal? CheckExit(IndicatorSnapshot x, Side side)
    {
        if (TargetHit(side, x.High, x.Low) is { } hit) return hit;
        if (s.EntryMode == EntryModes.Trend)
            return (side == Side.Long ? x.TrendScore <= s.TrendExit : x.TrendScore >= -s.TrendExit)
                ? new Signal(SignalType.Close, side, $"Hết xu hướng: điểm còn {x.TrendScore:+0.00;-0.00}", x.Close)
                : null;
        if (s.EntryMode == EntryModes.Momentum)
            return Trigger(side == Side.Long ? Side.Short : Side.Long, x, s) is not null
                ? new Signal(SignalType.Close, side, "Giá bứt mạnh ngược chiều", x.Close)
                : x.Time - _lastTrigger >= TimeSpan.FromHours(s.HoldHours) && Trigger(side, x, s) is null
                    ? new Signal(SignalType.Close, side, $"Hết {s.HoldHours:0} giờ giữ lệnh, không có cú bứt mới", x.Close)
                    : null;
        if (!s.EarlyExit) return null;

        (string Reason, double Price)? early = side == Side.Long
            ? x.PrevHist >= 0 && x.Hist < 0 ? ("Thoát sớm: MACD cắt xuống", x.Close) :
              x.Close < x.EmaSlow ? ($"Thoát sớm: đóng cửa dưới EMA{s.SlowEma}", x.Close) :
              null
            : x.PrevHist <= 0 && x.Hist > 0 ? ("Thoát sớm: MACD cắt lên", x.Close) :
              x.Close > x.EmaSlow ? ($"Thoát sớm: đóng cửa trên EMA{s.SlowEma}", x.Close) :
              null;
        return early is { } e ? new Signal(SignalType.Close, side, e.Reason, e.Price) : null;
    }

    private Signal? TargetHit(Side side, double high, double low)
    {
        // Nến chạm cả SL và TP: không biết cái nào trước -> giả định xấu nhất là SL.
        (string Reason, double Price, string Hit)? exit = side == Side.Long
            ? low <= StopLoss ? ("Chạm SL", StopLoss, "SL") :
              high >= TakeProfit ? ("Chạm TP", TakeProfit, "TP") :
              null
            : high >= StopLoss ? ("Chạm SL", StopLoss, "SL") :
              low <= TakeProfit ? ("Chạm TP", TakeProfit, "TP") :
              null;
        return exit is { } e ? new Signal(SignalType.Close, side, e.Reason, e.Price, Hit: e.Hit) : null;
    }
}
