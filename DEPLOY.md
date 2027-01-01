# Chạy bot 24/7 miễn phí trên Render

Bot chạy dạng Docker, dashboard có địa chỉ web công khai. Theo dõi 10 coin OKX Futures (BTC, ETH, SOL, XRP, DOGE,
BNB, ADA, AVAX, LINK, SUI) trên nến 1h với chiến lược Momentum, một tài khoản giả lập chung. Giao dịch giả lập chạy
liên tục không nghỉ (`--continuous`), mọi lệnh mọi coin ghi vào **một** file Excel `reports/OKX_10coin_1h_momentum_all.xlsx`.

Momentum vào lệnh khi giá bứt mạnh trong 12 giờ cùng chiều xu hướng lớn và giữ khoảng 24 giờ. Nó thắng khoảng 45% số lệnh,
nên vẫn có ngày và tháng âm. Hãy đánh giá theo quý, không theo ngày. Muốn giữ lệnh dài hơn, ít lệnh hơn: dùng nến `4h`
với `--leverage 5` (chiến lược Trend).

## 1. Đưa code lên GitHub

Tạo một repo (để **Private** cũng được) trên GitHub, rồi trong thư mục project:

```bash
git init
git add .
git commit -m "BTC signal bot"
git branch -M main
git remote add origin https://github.com/<tài-khoản>/<tên-repo>.git
git push -u origin main
```

## 2. Tạo service trên Render

1. Đăng nhập https://render.com bằng tài khoản GitHub.
2. **New → Blueprint** → chọn repo vừa tạo → **Apply**.
   Render đọc file `render.yaml`: Docker, gói **Free**, region **Frankfurt**.
3. Đợi build xong (lần đầu ~5 phút). Địa chỉ dashboard dạng `https://btc-signal-bot.onrender.com`.

> Không chọn region ở Mỹ (Oregon, Ohio, Virginia): Binance chặn IP Mỹ, bot sẽ báo lỗi 451.

## 3. Giữ bot không bị "ngủ"

Gói free của Render tự tắt app sau **15 phút không có ai truy cập** web. Bot tự kết nối ra Binance không tính là có người truy cập,
nên cần một dịch vụ ping miễn phí:

1. Đăng ký https://uptimerobot.com (free).
2. **Add New Monitor** → loại **HTTP(s)** → URL: `https://<tên-app>.onrender.com/health` → chu kỳ **5 phút**.

Gói free có 750 giờ/tháng, đủ cho 1 app chạy liên tục cả tháng (~744 giờ).

## 4. Đổi tham số

Sửa dòng `CMD` cuối `Dockerfile` rồi push lại (Render tự deploy lại), ví dụ:

```
CMD ["1h", "--continuous", "--capital", "1000", "--stake", "1%", "--leverage", "20", "--max-drawdown", "25%", "--headless"]
```

### Quy tắc nên theo

1. **Rủi ro chỉnh bằng `--stake`, không phải đòn bẩy.** Giữ 1% vốn mỗi lệnh; chỉ cân nhắc 2% khi chạy giả lập đủ lâu mà kết quả
   vẫn gần với backtest. Không vượt 3%.
2. **Chạy giả lập ít nhất 3 tháng và khoảng 100 lệnh** trước khi nghĩ tới tiền thật. Vài tuần lãi hay lỗ chưa nói lên điều gì.
3. **Đừng tắt `--max-drawdown`.** Backtest sụt nhiều nhất khoảng 17%; sụt tới 25% nghĩa là thị trường đã khác, cần xem lại.
   Ngưỡng này dành cho mức 1%. Ở mức 2% backtest sụt khoảng 26-30%, nên phải đặt ngưỡng khoảng 40%, nếu không bot sẽ dừng
   trong một đợt sụt bình thường. Bot chỉ dừng mở lệnh mới, lệnh đang mở vẫn chạy tới khi thoát. Muốn chạy tiếp: nâng ngưỡng, hoặc đổi tên file Excel cũ.
4. **Đừng đổi tham số sau vài lệnh thua.** Chuỗi 5-10 lệnh thua liên tiếp là bình thường khi tỷ lệ thắng khoảng 45%.
5. **Không dùng nến 5m/15m:** phí lớn hơn lãi mỗi lệnh.

Chọn coin khác: thêm `"--coins", "BTC,ETH,SOL"`. So sánh chiến lược trước khi đổi: chạy `dotnet run -- --research`
trên máy (10 coin × 15m/30m/1h × các chiến lược, có tính phí).

Hoặc trên Render: service → **Settings → Docker Command**.

## Chạy liên tục và file Excel

- Không có reset theo ngày: bot chạy mãi, lệnh mới được nối vào cùng một file.
- Khi app khởi động lại mà **file vẫn còn trên đĩa**, bot đọc lại toàn bộ lệnh cũ (kể cả lệnh đang mở) và chạy tiếp.
  Tắt app không đóng lệnh đang mở: lần chạy sau lệnh đó vẫn được theo dõi tới khi chạm TP/SL.

## Giới hạn của gói free

- **Ổ đĩa không giữ lâu dài**: mỗi lần Render deploy lại / khởi động lại app là file Excel mất, bot bắt đầu lại từ đầu.
  Tải file về định kỳ ở trang `/reports`. Muốn giữ lịch sử qua các lần khởi động lại cần ổ đĩa lâu dài
  (Render Disk — gói trả phí) hoặc lưu lệnh vào một database miễn phí bên ngoài.
- CPU yếu (0.1 vCPU): dashboard cập nhật mỗi 2 giây thay vì 0.5 giây.
- Ai có link đều xem được dashboard (không có mật khẩu). Bot chỉ đọc dữ liệu công khai, không có API key, không đặt lệnh thật.

## Xem log

Render → service → **Logs**: mỗi nến đóng in một dòng (giá, trạng thái thị trường, tài sản phiên), mỗi lần vào/ra lệnh in thêm một dòng.
