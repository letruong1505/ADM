# Phần mềm quản lý tài sản đa chi nhánh (v1.0)

Đây là **đợt 1** của v1.0: lõi nghiệp vụ và bảo mật, kèm unit test.
Các phần còn lại được làm ở các đợt sau (xem mục *Lộ trình*).

## Cấu trúc

```
AssetManager/
├── src/
│   └── AssetManager.Domain/            Lõi nghiệp vụ, không phụ thuộc giao diện hay DB
│       ├── Asset.cs                    Tài sản, khấu hao đường thẳng, khóa khi điều chuyển
│       ├── TransferOrder.cs            Phiếu điều chuyển: vòng đời và quy tắc
│       ├── TransferLine.cs             Dòng tài sản trong phiếu, kết quả khi nhận
│       ├── Enums.cs
│       ├── DomainRuleException.cs      Lỗi nghiệp vụ, thông điệp tiếng Việt
│       └── Security/
│           ├── PasswordPolicy.cs       12 ký tự, đủ 4 nhóm ký tự
│           ├── PasswordHasher.cs       PBKDF2-SHA256, 600.000 vòng, salt ngẫu nhiên
│           ├── RecoveryKey.cs          Mã khôi phục XXXX-XXXX-XXXX-XXXX, chỉ lưu bản băm
│           └── LockoutPolicy.cs        Khóa 15 phút sau 5 lần sai, nhân đôi, tối đa 24 giờ
└── tests/
    └── AssetManager.Domain.Tests/      xUnit
```

## Quy tắc nghiệp vụ đã mã hóa

- Điều chuyển đi qua: Draft → AwaitingDispatch → InTransit → AwaitingReceipt → Completed, hoặc Cancelled trước khi xuất kho.
- Một tài sản chỉ thuộc một phiếu mở. Khóa ngay khi thêm vào phiếu nháp.
- Không điều chuyển tài sản đã thanh lý, nhượng bán, đang sửa chữa hoặc chờ thanh lý.
- Điều chuyển liên chi nhánh chỉ hoàn tất khi mọi dòng đã được quét hoặc báo chênh lệch. Tài sản chênh lệch ở lại chi nhánh gửi.
- Chi nhánh sở hữu không đổi khi điều chuyển. Chi nhánh hiện tại đổi khi phiếu hoàn tất.
- Đổi người sử dụng giữ nguyên phòng ban và chi nhánh.
- Khấu hao đường thẳng, làm tròn xuống đến đồng; tháng cuối bù phần dư để tổng khấu hao đúng bằng nguyên giá.

## Cách chạy (cần Windows hoặc máy có .NET 8 SDK)

```bash
cd AssetManager
dotnet new sln -n AssetManager
dotnet sln add src/AssetManager.Domain/AssetManager.Domain.csproj
dotnet sln add tests/AssetManager.Domain.Tests/AssetManager.Domain.Tests.csproj
dotnet test
```

## Trạng thái kiểm thử

**Chưa biên dịch và chưa chạy test.** Môi trường phát triển hiện tại không có .NET SDK, nên mã mới được viết và rà soát bằng tay.
Bước đầu tiên khi nhận code: chạy `dotnet test`. Nếu có lỗi biên dịch hoặc test đỏ, gửi kết quả để sửa.

## Lộ trình còn lại của v1.0

1. **Đợt 2 – Dữ liệu:** EF Core + SQL Server, migration, repository, nhật ký thao tác không sửa được.
2. **Đợt 3 – API:** ASP.NET Core, xác thực, phân quyền theo chi nhánh ở tầng truy vấn, endpoint cho khôi phục mật khẩu.
3. **Đợt 4 – Giao diện WPF:** thiết lập lần đầu, danh mục, điều chuyển, kiểm kê quét mã, báo cáo.
4. **Đợt 5 – Tích hợp:** in nhãn (ZPL hoặc GDI), mã QR (QRCoder), nhập/xuất Excel, sao lưu tự động.
5. **Đợt 6 – Đóng gói:** installer MSI, kiểm thử tích hợp, nghiệm thu theo mục 12 của đặc tả.

## Điểm cần xác nhận với đặc tả

- Mục 6 ghi chi nhánh sở hữu cố định, nhưng mục 7.3 ghi khấu hao và báo cáo "chuyển theo ngày hiệu lực" khi điều chuyển liên chi nhánh. Hai ý này chưa khớp. Đợt này làm theo mục 6: chi nhánh sở hữu không đổi.
