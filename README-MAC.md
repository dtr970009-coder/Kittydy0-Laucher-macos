# KittyDy0 Launcher 6.0.1 — macOS

Bản macOS dùng giao diện desktop Avalonia thực sự, không còn đóng gói CLI giả thành ứng dụng mở Terminal.

## Kiến trúc hỗ trợ

- **Apple Silicon:** `osx-arm64` (M1/M2/M3/M4 và các máy ARM64 tương thích).
- **Intel:** `osx-x64`.
- Hai file DMG được build riêng; tải đúng kiến trúc của máy Mac.
- .NET runtime được đóng kèm, không cần cài .NET SDK/runtime.
- Java được launcher tự tìm hoặc tải theo kiến trúc CPU của macOS.

## Tính năng hiện có

- Tạo, chọn, nhân bản và xóa instance Minecraft độc lập.
- Tải danh sách phiên bản Minecraft và khởi chạy qua CmlLib.
- Quản lý RAM, thư mục game, thư mục mods và dữ liệu launcher.
- Cài Fabric, Quilt, Forge và NeoForge.
- Tìm kiếm và cài Mods / Resource Packs từ Modrinth hoặc CurseForge.
- Nhập Modrinth `.mrpack`, CurseForge `.zip` và ZIP modpack thường.
- Đăng nhập Offline, Microsoft/Xbox và Ely.by.
- Nhật ký và tiến trình tải/cài đặt.
- Tự vào server KittyDy0: `kittydy0.online:25191` (Java).

Dữ liệu lưu tại `~/Library/Application Support/KittyDy0Launcher`.

## Tải bản cài đặt

Workflow **Build KittyDy0 Launcher for macOS** tạo các artifact:
- `KittyDy0Launcher-macOS-osx-arm64`
- `KittyDy0Launcher-macOS-osx-x64`

Mỗi artifact chứa DMG. Mở DMG và kéo ứng dụng vào Applications.

## Chữ ký ứng dụng

Workflow ký ad-hoc để đóng gói và kiểm tra bundle. Bản CI hiện chưa được ký bằng Apple Developer ID và notarize; macOS có thể hiển thị cảnh báo nhà phát triển khi mở lần đầu. Phiên bản này chưa có chứng nhận notarization.

## Giới hạn chưa hoàn thành

- Cần GitHub Actions build thành công trước khi coi đây là bản phát hành.
- Chưa kiểm thử giao diện trực tiếp trên máy Mac Intel và Apple Silicon vật lý.
- Mở file `.mrpack` bằng double-click trong Finder và cơ chế chỉ chạy một launcher chưa được triển khai.
- Sunrise/Horizon Rust và một số tích hợp riêng Windows không có trong bản macOS hiện tại.
