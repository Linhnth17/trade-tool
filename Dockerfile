# ── Build ──
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY BtcSignalBot.csproj .
RUN dotnet restore
COPY . .
RUN dotnet publish BtcSignalBot.csproj -c Release -o /app --no-restore

# ── Run ──
FROM mcr.microsoft.com/dotnet/runtime:8.0
# fonts: ClosedXML cần font để tự canh độ rộng cột Excel; tzdata: hiển thị giờ Việt Nam
RUN apt-get update \
 && apt-get install -y --no-install-recommends fonts-dejavu-core tzdata \
 && rm -rf /var/lib/apt/lists/*
ENV TZ=Asia/Ho_Chi_Minh \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false
WORKDIR /app
COPY --from=build /app .

# Render/Railway/Fly tự cấp biến PORT; chạy local thì mặc định 8080
ENV PORT=8080
EXPOSE 8080

# 10 coin OKX Futures, nến 1h, chiến lược Breakout, chạy liên tục không nghỉ:
# mọi lệnh mọi coin ghi vào một file reports/OKX_10coin_1h_all.xlsx.
# Đổi tham số ở đây (hoặc "Docker Command" trên Render) nếu muốn: coin, nến, vốn, tiền mỗi lệnh, đòn bẩy...
# Lưu ý: nến 1h có SL thường cách giá vào > 1%, đòn bẩy 100x bị thanh lý ở ~0.6% → nên dùng ≤ 20x.
ENTRYPOINT ["dotnet", "BtcSignalBot.dll"]
CMD ["1h", "--continuous", "--capital", "1000", "--stake", "10", "--leverage", "100", "--headless", "--set", "EntryMode=Breakout"]
