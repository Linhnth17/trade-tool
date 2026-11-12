using System.Runtime.CompilerServices;

namespace BtcSignalBot;

/// <summary>Nguồn dữ liệu nến của một sàn: lịch sử qua REST, real-time qua WebSocket.</summary>
public interface IMarketData : IDisposable
{
    /// <summary>Tên hiển thị, vd. "OKX Futures".</summary>
    string Market { get; }

    /// <summary>Tải tối đa <paramref name="total"/> nến ĐÃ ĐÓNG gần nhất, cũ → mới.</summary>
    Task<List<Candle>> GetHistoryAsync(string symbol, string interval, int total, CancellationToken ct);

    /// <summary>
    /// Stream nến real-time của nhiều symbol trên MỘT kết nối. Trả về (symbol, nến, đã đóng chưa).
    /// Kết thúc khi server đóng kết nối.
    /// </summary>
    IAsyncEnumerable<(string Symbol, Candle Candle, bool IsClosed)> StreamManyAsync(
        IReadOnlyList<string> symbols, string interval, CancellationToken ct);

    /// <summary>Đòn bẩy tối đa sàn cho phép với symbol này (null = không biết).</summary>
    Task<double?> MaxLeverageAsync(string symbol, CancellationToken ct) => Task.FromResult<double?>(null);

    /// <summary>Stream một symbol.</summary>
    async IAsyncEnumerable<(Candle Candle, bool IsClosed)> StreamKlinesAsync(
        string symbol, string interval, [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var (_, candle, closed) in StreamManyAsync([symbol], interval, ct))
            yield return (candle, closed);
    }
}
