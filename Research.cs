using System.Globalization;
using System.Text;

namespace BtcSignalBot;

/// <summary>
/// So sánh chiến lược: chạy mọi chế độ vào lệnh trên nhiều coin × nhiều khung giờ, có tính phí.
/// Nến tải từ sàn được lưu tạm ở thư mục cache/ (6 giờ) để chạy lại nhanh.
/// Chỉ số chính là tổng % lãi/lỗ ròng của các lệnh khi mỗi lệnh cùng một số tiền (giống tài khoản giả lập),
/// tách 2 nửa thời gian để xem chiến lược có ổn định hay chỉ ăn may một giai đoạn.
/// </summary>
public static class Research
{
    public static readonly string[] Top10 = ["BTC", "ETH", "SOL", "XRP", "DOGE", "BNB", "ADA", "AVAX", "LINK", "SUI"];

    public static async Task RunAsync(IMarketData client, string[] coins, string[] intervals, string[] modes,
        int candleCount, Func<string, StrategySettings> settingsFor, CancellationToken ct)
    {
        var rows = new List<Row>();
        foreach (var interval in intervals)
        {
            foreach (var coin in coins)
            {
                var candles = await LoadAsync(client, coin + "USDT", interval, candleCount, ct);
                if (candles.Count < 500) { Console.WriteLine($"  {coin} {interval}: chỉ có {candles.Count} nến, bỏ qua"); continue; }
                foreach (var mode in modes)
                {
                    var s = settingsFor(mode);
                    var bt = Backtester.Run(candles, s);
                    var mid = bt.From + (bt.To - bt.From) / 2;
                    rows.Add(new Row(interval, mode, coin, bt,
                        bt.TradeReturns.Where(t => t.Time < mid).Sum(t => t.NetReturn) * 100,
                        bt.TradeReturns.Where(t => t.Time >= mid).Sum(t => t.NetReturn) * 100));
                }
            }
        }

        // ── Bảng tổng hợp theo khung giờ × chế độ ──
        Console.WriteLine();
        Console.WriteLine("Tổng hợp (mỗi lệnh cùng số tiền, đã trừ phí; % là tổng lãi/lỗ các lệnh trên giá trị vị thế):");
        Console.WriteLine($"{"Khung",-5} {"Chế độ",-15} {"Lệnh",6} {"Thắng",6} {"Tổng %",8} {"TB/coin",8} {"Nửa 1",8} {"Nửa 2",8} {"PF",5} {"Coin lời",8} {"DD TB",6}");
        foreach (var g in rows.GroupBy(r => (r.Interval, r.Mode)).OrderBy(g => Array.IndexOf(intervals, g.Key.Interval))
                     .ThenByDescending(g => g.Sum(r => r.Bt.SumReturnPct)))
        {
            var all = g.SelectMany(r => r.Bt.TradeReturns).ToList();
            int trades = all.Count;
            double win = trades > 0 ? (double)all.Count(t => t.NetReturn > 0) / trades : 0;
            double sum = all.Sum(t => t.NetReturn) * 100;
            double pfWin = all.Where(t => t.NetReturn > 0).Sum(t => t.NetReturn), pfLoss = -all.Where(t => t.NetReturn < 0).Sum(t => t.NetReturn);
            double pf = pfLoss > 0 ? pfWin / pfLoss : 0;
            int profitable = g.Count(r => r.Bt.SumReturnPct > 0);
            Console.WriteLine($"{g.Key.Interval,-5} {g.Key.Mode,-15} {trades,6} {win,6:P0} {sum,8:+0.0;-0.0} {sum / g.Count(),8:+0.00;-0.00} " +
                              $"{g.Sum(r => r.FirstHalf),8:+0.0;-0.0} {g.Sum(r => r.SecondHalf),8:+0.0;-0.0} {pf,5:0.00} " +
                              $"{profitable,4}/{g.Count(),-3} {g.Average(r => r.Bt.MaxDrawdownPct),6:0.0}");
        }

        // ── Chi tiết từng coin cho 3 tổ hợp tốt nhất ──
        var best = rows.GroupBy(r => (r.Interval, r.Mode)).OrderByDescending(g => g.Sum(r => r.Bt.SumReturnPct)).Take(3);
        foreach (var g in best)
        {
            Console.WriteLine();
            Console.WriteLine($"Chi tiết {g.Key.Interval} {g.Key.Mode}:");
            foreach (var r in g.OrderByDescending(r => r.Bt.SumReturnPct))
                Console.WriteLine($"  {r.Coin,-5} lệnh {r.Bt.Trades,4}  thắng {(r.Bt.Trades > 0 ? (double)r.Bt.Wins / r.Bt.Trades : 0),4:P0}  " +
                                  $"tổng {r.Bt.SumReturnPct,7:+0.0;-0.0}%  PF {r.Bt.ProfitFactor,5:0.00}  DD {r.Bt.MaxDrawdownPct,5:0.0}%  " +
                                  $"mua&giữ {r.Bt.BuyAndHoldPct,6:+0.0;-0.0}%  ({r.Bt.From.ToLocalTime():dd/MM} → {r.Bt.To.ToLocalTime():dd/MM})");
        }
    }

    private sealed record Row(string Interval, string Mode, string Coin, BacktestResult Bt, double FirstHalf, double SecondHalf);

    /// <summary>Tải nến (có cache 6 giờ trong thư mục cache/).</summary>
    public static async Task<List<Candle>> LoadAsync(IMarketData client, string symbol, string interval, int count, CancellationToken ct)
    {
        Directory.CreateDirectory("cache");
        string file = Path.Combine("cache", $"{client.Market.Replace(' ', '_')}_{symbol}_{interval}_{count}.csv");
        if (File.Exists(file) && DateTime.UtcNow - File.GetLastWriteTimeUtc(file) < TimeSpan.FromHours(6))
        {
            return File.ReadLines(file).Select(line =>
            {
                var p = line.Split(',');
                double D(int i) => double.Parse(p[i], CultureInfo.InvariantCulture);
                return new Candle(DateTimeOffset.FromUnixTimeMilliseconds(long.Parse(p[0])), D(1), D(2), D(3), D(4), D(5));
            }).ToList();
        }

        Console.Write($"  Tải {symbol} {interval}… ");
        var candles = await client.GetHistoryAsync(symbol, interval, count, ct);
        Console.WriteLine($"{candles.Count} nến");
        var sb = new StringBuilder();
        foreach (var c in candles)
            sb.Append(c.OpenTime.ToUnixTimeMilliseconds()).Append(',')
              .Append(string.Join(',', new[] { c.Open, c.High, c.Low, c.Close, c.Volume }.Select(v => v.ToString("R", CultureInfo.InvariantCulture))))
              .Append('\n');
        await File.WriteAllTextAsync(file, sb.ToString(), ct);
        return candles;
    }
}
