# ==========================================
# STAGE 1: Dùng .NET SDK để Restore toàn bộ NuGet
# ==========================================
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build-env
WORKDIR /app

# ---- CHÈN THÊM ĐOẠN NÀY ĐỂ CÀI NODEJS & NPX ----
RUN apt-get update && apt-get install -y curl \
    && curl -fsSL https://deb.nodesource.com/setup_20.x | bash - \
    && apt-get install -y nodejs \
    && rm -rf /var/lib/apt/lists/*
# ------------------------------------------------
# ---- [THÊM MỚI BƯỚC NÀY] ----
# Copy file package.json và package-lock.json (nếu có) vào để cài đặt thư viện Tailwind CSS
# (Giả sử file package.json nằm ở thư mục gốc hoặc trong thư mục LandingPage)
COPY FriseurBooking.LandingPage/FriseurBooking.LandingPage/package*.json ./FriseurBooking.LandingPage/FriseurBooking.LandingPage/

RUN cd FriseurBooking.LandingPage/FriseurBooking.LandingPage && npm install
# -----------------------------

# Copy file Solution (.sln) vào trước
COPY FriseurBooking.sln ./

# Copy toàn bộ file .csproj vào ĐÚNG tên thư mục thực tế để .sln ánh xạ đúng đường dẫn
COPY FriseurBooking.Domain/FriseurBooking.Domain.csproj ./FriseurBooking.Domain/
COPY FriseurBooking.Application/FriseurBooking.Application.csproj ./FriseurBooking.Application/
COPY FriseurBooking.Infrastructure/FriseurBooking.Infrastructure.csproj ./FriseurBooking.Infrastructure/
COPY FriseurBooking.Migrator/FriseurBooking.Migrator.csproj ./FriseurBooking.Migrator/

# 1. COPY FILE WEBAPI (Copy file .csproj vào để thỏa mãn điều kiện của file .sln khi restore)
COPY FriseurBooking.WebApi/FriseurBooking.WebApi.csproj ./FriseurBooking.WebApi/

# 2. COPY THÊM PROJECT DOMAIN.TESTS MỚI PHÁT HIỆN
COPY FriseurBooking.Domain.Tests/FriseurBooking.Domain.Tests.csproj ./FriseurBooking.Domain.Tests/
COPY FriseurBooking.Tests/FriseurBooking.Tests.csproj ./FriseurBooking.Tests/

# COPY 2 dự án Blazor LandingPage
COPY FriseurBooking.LandingPage/FriseurBooking.LandingPage/FriseurBooking.LandingPage.csproj ./FriseurBooking.LandingPage/FriseurBooking.LandingPage/
COPY FriseurBooking.LandingPage/FriseurBooking.LandingPage.Client/FriseurBooking.LandingPage.Client.csproj ./FriseurBooking.LandingPage/FriseurBooking.LandingPage.Client/

# Tiến hành Restore toàn bộ gói NuGet thông qua file Solution (.sln)
RUN dotnet restore FriseurBooking.sln

# ==========================================
# STAGE 2: Chạy Unit Test (Đảm bảo an toàn trước khi build)
# ==========================================
FROM build-env AS tester
WORKDIR /app
# Copy toàn bộ mã nguồn vào container
COPY . ./
# Ra lệnh chạy test cho TOÀN BỘ Solution luôn cho an toàn và tiện lợi, thay vì chạy từng project test lẻ
RUN dotnet test FriseurBooking.sln -c Release 

# ==========================================
# STAGE 3: Build & Publish các dự án chạy chính
# ==========================================
FROM tester AS publisher
WORKDIR /app

# Build dự án LandingPage (Blazor Monolith)
RUN dotnet publish FriseurBooking.LandingPage/FriseurBooking.LandingPage/FriseurBooking.LandingPage.csproj -c Release -o /app/out-landing --no-restore

# Build công cụ chạy migrations bằng DbUp
RUN dotnet publish FriseurBooking.Migrator/FriseurBooking.Migrator.csproj -c Release -o /app/out-migrator --no-restore

# ==========================================
# STAGE 4: Runtime cho LandingPage (Blazor) - Vẫn giữ để Docker Compose gọi
# ==========================================
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime-landing
WORKDIR /app
COPY --from=publisher /app/out-landing .
EXPOSE 8080
ENTRYPOINT ["dotnet", "FriseurBooking.LandingPage.dll"]

# ==========================================
# STAGE 5: Runtime cho Migrator (DbUp) - Vẫn giữ để Docker Compose gọi
# ==========================================
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime-migrator
WORKDIR /app
COPY --from=publisher /app/out-migrator .
ENTRYPOINT ["dotnet", "FriseurBooking.Migrator.dll"]

# ==========================================
# STAGE 6: Runtime gộp (Dành riêng cho Render) - Để ở CUỐI CÙNG file Dockerfile
# ==========================================
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime-render
WORKDIR /app

# Copy cả 2 vào chung một chỗ
COPY --from=publisher /app/out-landing .
COPY --from=publisher /app/out-migrator ./migrator/

# Tạo script chạy tuần tự cho Render
RUN echo '#!/bin/bash\n\
dotnet ./migrator/FriseurBooking.Migrator.dll\n\
exec dotnet FriseurBooking.LandingPage.dll' > /app/entrypoint.sh \
&& chmod +x /app/entrypoint.sh

EXPOSE 8080
ENTRYPOINT ["/app/entrypoint.sh"]
