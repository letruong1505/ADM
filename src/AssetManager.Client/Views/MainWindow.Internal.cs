using System.Windows.Documents;
using System.Windows.Media;
using AssetManager.Client.Services;

namespace AssetManager.Client.Views;

/// <summary>
/// Điều chuyển nội bộ: kế toán lập phiếu thông báo chuyển tài sản giữa các tầng/phòng trong một chi nhánh.
/// Lập phiếu → thêm tài sản (chọn từ danh sách hoặc quét mã) → Thông báo điều chuyển: tài sản đổi phòng ngay,
/// các tài khoản thấy chi nhánh nhận thông báo trong phần mềm. In phiếu thông báo để ký và dán.
/// </summary>
public partial class MainWindow
{
    private sealed record InternalRow(Guid Id, string Number, string Branch, string To, string Status, string Effective,
        string Reason, int Count, Guid BranchId, Guid? ToId, string RawStatus);

    private sealed record InternalLineRow(Guid AssetId, string Code, string Name, string From, string To);

    private readonly DataGrid _internalGrid = new()
    {
        AutoGenerateColumns = false, IsReadOnly = true, SelectionMode = DataGridSelectionMode.Single, CanUserAddRows = false
    };

    private readonly DataGrid _internalLines = new()
    {
        AutoGenerateColumns = false, IsReadOnly = true, SelectionMode = DataGridSelectionMode.Extended, CanUserAddRows = false
    };

    private readonly TextBox _internalScan = new() { Width = 170, Margin = new Thickness(0, 0, 12, 0) };
    private readonly TextBlock _internalInfo = new() { Foreground = Brushes.Gray, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
    private List<InternalRow> _internalRows = new();
    private JsonElement? _internalDetail;

    private static string InternalStatus(string status) => status switch
    {
        "Draft" => "Nháp",
        "Completed" => "Đã thông báo",
        "Cancelled" => "Đã hủy",
        _ => Labels.TransferStatus(status)
    };

    private TabItem BuildInternalTab()
    {
        var create = new Button { Content = "+ Lập phiếu nội bộ", Style = (Style)FindResource("AccentButton") };
        var pick = new Button { Content = "Chọn thiết bị..." };
        var removeLine = new Button { Content = "Bỏ thiết bị đã chọn" };
        var announce = new Button { Content = "Thông báo điều chuyển", Style = (Style)FindResource("GreenButton") };
        var print = new Button { Content = "In phiếu thông báo" };
        var cancel = new Button { Content = "Hủy phiếu" };
        foreach (var b in new[] { create, pick, removeLine, announce, cancel }) b.IsEnabled = Can("internal");
        _internalScan.IsEnabled = Can("internal");
        _internalScan.ToolTip = "Chọn phiếu nháp ở dưới, đặt con trỏ vào đây rồi bắn súng mã vạch để thêm thiết bị vào phiếu";

        _internalGrid.Columns.Add(Col("Số phiếu", "Number", 130));
        _internalGrid.Columns.Add(Col("Chi nhánh", "Branch", 90));
        _internalGrid.Columns.Add(Col("Chuyển đến", "To", 200));
        _internalGrid.Columns.Add(StatusCol("Trạng thái", "Status", 120));
        _internalGrid.Columns.Add(Col("Ngày hiệu lực", "Effective", 110));
        _internalGrid.Columns.Add(Col("Số thiết bị", "Count", 90));
        _internalGrid.Columns.Add(StarCol("Lý do", "Reason"));
        _internalGrid.SelectionChanged += async (_, _) => await LoadInternalLinesAsync();

        _internalLines.Columns.Add(Col("Mã tài sản", "Code", 130));
        _internalLines.Columns.Add(StarCol("Tên thiết bị", "Name"));
        _internalLines.Columns.Add(Col("Từ tầng/phòng", "From", 220));
        _internalLines.Columns.Add(Col("Đến tầng/phòng", "To", 220));

        create.Click += async (_, _) => await CreateInternalAsync();
        pick.Click += async (_, _) => await PickInternalAssetsAsync();
        removeLine.Click += async (_, _) => await RemoveInternalLinesAsync();
        announce.Click += async (_, _) => await AnnounceInternalAsync();
        print.Click += (_, _) => PrintInternal();
        cancel.Click += async (_, _) => await CancelInternalAsync();
        _internalScan.KeyDown += async (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter) return;
            var code = _internalScan.Text.Trim();
            _internalScan.Text = string.Empty;
            if (code.Length == 0 || SelectedDraft() is not { } row) return;
            await RunInternal(async () =>
            {
                var asset = await _api.GetAsync($"/api/assets/by-code/{Uri.EscapeDataString(code)}");
                await _api.PostAsync($"/api/transfers/{row.Id}/assets", new { assetId = asset.GetGuid("id") });
            });
        };

        var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        bar.Children.Add(create);
        bar.Children.Add(new TextBlock { Text = "Quét mã thêm vào phiếu:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 6, 0) });
        bar.Children.Add(_internalScan);
        foreach (var b in new[] { pick, removeLine, announce, print, cancel }) bar.Children.Add(b);

        var grid = new Grid { Margin = new Thickness(8) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1.2, GridUnitType.Star) });
        var hint = UiKit.Hint("Chuyển thiết bị giữa các tầng/phòng trong cùng chi nhánh: lập phiếu, chọn thiết bị, rồi bấm Thông báo điều chuyển. "
            + "Thiết bị đổi phòng ngay, kế toán và quản lý của chi nhánh nhận thông báo trong phần mềm. Chuyển sang chi nhánh khác thì dùng mục Điều chuyển.");
        var linesTitle = new TextBlock { Text = "Thiết bị trong phiếu đang chọn:", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 6) };
        Grid.SetRow(hint, 0);
        Grid.SetRow(bar, 1);
        Grid.SetRow(_internalGrid, 2);
        Grid.SetRow(linesTitle, 3);
        var bottom = new DockPanel();
        DockPanel.SetDock(_internalInfo, Dock.Bottom);
        bottom.Children.Add(_internalInfo);
        bottom.Children.Add(_internalLines);
        Grid.SetRow(bottom, 4);
        foreach (UIElement e in new UIElement[] { hint, bar, _internalGrid, linesTitle, bottom }) grid.Children.Add(e);

        return new TabItem { Header = "Điều chuyển nội bộ", Tag = "\uE8EE", Content = grid };
    }

    private async Task LoadInternalAsync()
    {
        var selected = (_internalGrid.SelectedItem as InternalRow)?.Id;
        var items = await _api.GetAsync("/api/transfers");
        _internalRows = items.EnumerateArray().Where(t => t.Str("kind") == "Internal").Select(t => new InternalRow(
                t.GetGuid("id"), t.Str("number"), BranchCode(t.GuidOrNull("fromBranchId")),
                _org.LocationPath(t.GuidOrNull("toDepartmentId")), InternalStatus(t.Str("status")),
                Labels.Date(t.DateOrNull("effectiveDate")), t.Str("reason"),
                t.TryGetProperty("lines", out var l) && l.ValueKind == JsonValueKind.Array ? l.GetArrayLength() : 0,
                t.GetGuid("fromBranchId"), t.GuidOrNull("toDepartmentId"), t.Str("status")))
            .OrderByDescending(r => r.RawStatus == "Draft").ThenByDescending(r => r.Number)
            .ToList();
        _internalGrid.ItemsSource = _internalRows;
        var keep = _internalRows.FirstOrDefault(r => r.Id == selected);
        if (keep is not null) _internalGrid.SelectedItem = keep;
        else { _internalLines.ItemsSource = null; _internalDetail = null; _internalInfo.Text = string.Empty; }
    }

    private async Task LoadInternalLinesAsync()
    {
        if (_internalGrid.SelectedItem is not InternalRow row)
        {
            _internalLines.ItemsSource = null;
            _internalDetail = null;
            return;
        }
        try
        {
            var detail = await _api.GetAsync($"/api/transfers/{row.Id}");
            _internalDetail = detail;
            var to = _org.LocationPath(row.ToId);
            _internalLines.ItemsSource = detail.GetProperty("lines").EnumerateArray().Select(l =>
            {
                var from = _org.LocationPath(l.GuidOrNull("fromDepartmentId"));
                return new InternalLineRow(l.GetGuid("assetId"), l.Str("assetCode"), l.Str("assetName"),
                    from.Length == 0 ? "(kho chung)" : from, to);
            }).ToList();
            _internalInfo.Text = row.RawStatus switch
            {
                "Draft" => "Phiếu nháp: thêm đủ thiết bị rồi bấm Thông báo điều chuyển.",
                "Completed" => $"Đã thông báo ngày {Labels.Date(detail.DateOrNull("completedOn"))}. Thiết bị đã ở phòng mới.",
                _ => string.Empty
            };
        }
        catch (ApiException ex) { ShowError(ex.Message); }
    }

    private InternalRow? SelectedDraft()
    {
        if (_internalGrid.SelectedItem is not InternalRow row)
        {
            ShowError("Chọn một phiếu điều chuyển nội bộ.");
            return null;
        }
        if (row.RawStatus != "Draft")
        {
            ShowError($"Phiếu {row.Number} đã {row.Status.ToLowerInvariant()}, không sửa được.");
            return null;
        }
        return row;
    }

    private async Task RunInternal(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (ApiException ex) { ShowError(ex.Message); }
        await LoadAssetsAsync();
        await LoadInternalAsync();
        await LoadInternalLinesAsync();
    }

    private string NextInternalNumber()
    {
        var prefix = $"NB-{DateTime.Today:yyyy}-";
        var max = _internalRows.Select(r => r.Number)
            .Where(n => n.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(n => int.TryParse(n[prefix.Length..], out var x) ? x : 0)
            .DefaultIfEmpty(0).Max();
        return $"{prefix}{max + 1:0000}";
    }

    private async Task CreateInternalAsync()
    {
        if (_org.Branches.Count == 0)
        {
            ShowError("Chưa có chi nhánh nào trong phạm vi của bạn.");
            return;
        }
        var dlg = UiKit.Dialog(this, "Lập phiếu điều chuyển nội bộ", 560);
        var branch = new ComboBox { ItemsSource = _org.Branches.Select(b => new Item<Guid>(b.Id, _org.BranchLabel(b))).ToList(), SelectedIndex = 0 };
        var to = new ComboBox();
        void FillRooms()
        {
            if (branch.SelectedItem is Item<Guid> b)
            {
                to.ItemsSource = _org.LocationChoices(b.Value).Where(c => c.Value is not null).ToList();
                to.SelectedIndex = 0;
            }
        }
        branch.SelectionChanged += (_, _) => FillRooms();
        FillRooms();
        var number = new TextBox { Text = NextInternalNumber() };
        var reason = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 54 };
        var date = new DatePicker { SelectedDate = DateTime.Today };
        var error = UiKit.Error();
        var ok = UiKit.Button("Lập phiếu", isDefault: true);
        var cancel = UiKit.Button("Hủy", isCancel: true);
        Guid? createdId = null;
        ok.Click += async (_, _) =>
        {
            try
            {
                if (branch.SelectedItem is not Item<Guid> b) throw new ApiException("Chọn chi nhánh.");
                if (to.SelectedItem is not Item<Guid?> { Value: { } room }) throw new ApiException("Chọn tầng/phòng chuyển đến. Chi nhánh chưa có phòng thì thêm ở mục Đơn vị.");
                if (date.SelectedDate is not DateTime d) throw new ApiException("Chọn ngày hiệu lực.");
                var r = await _api.PostAsync("/api/transfers", new
                {
                    number = number.Text.Trim(), kind = "Internal", fromBranchId = b.Value, toBranchId = b.Value, toDepartmentId = room,
                    reason = reason.Text.Trim(), effectiveDate = DateOnly.FromDateTime(d)
                });
                createdId = r.GetGuid("id");
                dlg.DialogResult = true;
            }
            catch (ApiException ex) { error.Text = ex.Message; }
        };
        dlg.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                UiKit.Form(("Số phiếu", number), ("Chi nhánh", branch), ("Chuyển đến tầng/phòng", to), ("Lý do", reason), ("Ngày hiệu lực", date)),
                UiKit.Hint("Sau khi lập phiếu, bấm \"Chọn thiết bị...\" hoặc quét mã để thêm thiết bị cần chuyển."),
                error, UiKit.Buttons(ok, cancel)
            }
        };
        if (dlg.ShowDialog() != true) return;
        await LoadInternalAsync();
        _internalGrid.SelectedItem = _internalRows.FirstOrDefault(r => r.Id == createdId);
        if (createdId is not null) await PickInternalAssetsAsync();
    }

    /// <summary>Chọn nhiều thiết bị của chi nhánh, lọc theo phòng đang để, rồi thêm vào phiếu nháp.</summary>
    private async Task PickInternalAssetsAsync()
    {
        if (SelectedDraft() is not { } row) return;
        var inNotice = (_internalLines.ItemsSource as IEnumerable<InternalLineRow>)?.Select(l => l.AssetId).ToHashSet() ?? new HashSet<Guid>();
        var candidates = _allAssets.Where(a => a.BranchId == row.BranchId && a.LocationId != row.ToId && !inNotice.Contains(a.Id)).ToList();
        var dlg = UiKit.Dialog(this, $"Chọn thiết bị cho phiếu {row.Number}", 640);
        var rooms = new List<Item<Guid?>> { new(Guid.Empty, "Tất cả tầng/phòng") };
        rooms.AddRange(_org.LocationChoices(row.BranchId));
        var from = new ComboBox { ItemsSource = rooms, SelectedIndex = 0 };
        var list = new ListBox { SelectionMode = SelectionMode.Multiple, Height = 320 };
        void Fill()
        {
            var f = (from.SelectedItem as Item<Guid?>)?.Value;
            list.ItemsSource = candidates
                .Where(a => f == Guid.Empty || a.LocationId == f)
                .Select(a => new Item<Guid>(a.Id, $"{a.Code} - {a.Name} · {(a.Location.Length == 0 ? "kho chung" : a.Location)}"))
                .ToList();
        }
        from.SelectionChanged += (_, _) => Fill();
        Fill();
        var ok = UiKit.Button("Thêm vào phiếu", isDefault: true);
        var cancel = UiKit.Button("Đóng", isCancel: true);
        ok.Click += (_, _) => dlg.DialogResult = true;
        dlg.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Children =
            {
                UiKit.Form(("Đang ở tầng/phòng", from)),
                UiKit.Hint("Bấm vào từng thiết bị để chọn (bấm lại để bỏ chọn). Thiết bị đã ở phòng đích không hiện ở đây."),
                list, UiKit.Buttons(ok, cancel)
            }
        };
        if (dlg.ShowDialog() != true) return;
        var chosen = list.SelectedItems.OfType<Item<Guid>>().ToList();
        if (chosen.Count == 0) return;
        await RunInternal(async () =>
        {
            foreach (var a in chosen)
                await _api.PostAsync($"/api/transfers/{row.Id}/assets", new { assetId = a.Value });
        });
    }

    private async Task RemoveInternalLinesAsync()
    {
        if (SelectedDraft() is not { } row) return;
        var lines = _internalLines.SelectedItems.OfType<InternalLineRow>().ToList();
        if (lines.Count == 0)
        {
            ShowError("Chọn thiết bị cần bỏ ở bảng dưới.");
            return;
        }
        await RunInternal(async () =>
        {
            foreach (var l in lines)
                await _api.DeleteAsync($"/api/transfers/{row.Id}/assets/{l.AssetId}");
        });
    }

    private async Task AnnounceInternalAsync()
    {
        if (SelectedDraft() is not { } row) return;
        var count = (_internalLines.ItemsSource as IEnumerable<InternalLineRow>)?.Count() ?? 0;
        if (count == 0)
        {
            ShowError("Phiếu chưa có thiết bị nào.");
            return;
        }
        if (!Confirm(this, $"Thông báo phiếu {row.Number}: {count} thiết bị chuyển sang {row.To}?\n\n"
                           + "Thiết bị đổi phòng ngay, kế toán và quản lý của chi nhánh nhận thông báo. Sau đó không sửa phiếu được nữa."))
            return;
        await RunInternal(() => _api.PostAsync($"/api/transfers/{row.Id}/announce", new { date = DateOnly.FromDateTime(DateTime.Today) }));
        if (Confirm(this, "Đã thông báo. In phiếu thông báo để ký và dán ở phòng?"))
            PrintInternal();
    }

    private async Task CancelInternalAsync()
    {
        if (SelectedDraft() is not { } row) return;
        if (!Confirm(this, $"Hủy phiếu {row.Number}? Thiết bị trong phiếu giữ nguyên phòng cũ.")) return;
        await RunInternal(() => _api.PostAsync($"/api/transfers/{row.Id}/cancel"));
    }

    private void PrintInternal()
    {
        if (_internalGrid.SelectedItem is not InternalRow row || _internalDetail is null)
        {
            ShowError("Chọn một phiếu điều chuyển nội bộ.");
            return;
        }
        var lines = (_internalLines.ItemsSource as IEnumerable<InternalLineRow>)?.ToList() ?? new List<InternalLineRow>();
        var branch = _org.Branches.FirstOrDefault(b => b.Id == row.BranchId);
        var company = _license.ValueKind == JsonValueKind.Object ? _license.Str("customer") : string.Empty;
        try
        {
            var dialog = new PrintDialog();
            if (dialog.ShowDialog() != true) return;
            var doc = InternalNoticeDocument.Build(company, branch is null ? row.Branch : _org.BranchLabel(branch), row, lines,
                UserText.Text, dialog.PrintableAreaWidth);
            dialog.PrintDocument(((IDocumentPaginatorSource)doc).DocumentPaginator, $"Phiếu điều chuyển nội bộ {row.Number}");
        }
        catch (Exception ex)
        {
            ShowError("Không in được phiếu: " + ex.Message);
        }
    }

    /// <summary>Phiếu thông báo điều chuyển nội bộ khổ A4: thông tin phiếu, bảng thiết bị, chữ ký.</summary>
    private static class InternalNoticeDocument
    {
        public static FlowDocument Build(string company, string branch, InternalRow row, IReadOnlyList<InternalLineRow> lines, string createdBy, double width)
        {
            var doc = new FlowDocument
            {
                PagePadding = new Thickness(56, 48, 56, 48), ColumnWidth = double.PositiveInfinity, PageWidth = width,
                FontFamily = new FontFamily("Segoe UI"), FontSize = 12.5
            };
            if (company.Length > 0)
                doc.Blocks.Add(new Paragraph(new Run(company.ToUpperInvariant())) { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0) });
            doc.Blocks.Add(new Paragraph(new Run($"Chi nhánh: {branch}")) { Margin = new Thickness(0, 0, 0, 14) });
            doc.Blocks.Add(new Paragraph(new Run("PHIẾU THÔNG BÁO ĐIỀU CHUYỂN NỘI BỘ TÀI SẢN"))
            {
                FontSize = 17, FontWeight = FontWeights.Bold, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 6, 0, 2)
            });
            doc.Blocks.Add(new Paragraph(new Run($"Số: {row.Number}   ·   Ngày hiệu lực: {row.Effective}"))
            {
                TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 14)
            });
            doc.Blocks.Add(new Paragraph(new Run($"Chuyển đến: {row.To}")) { Margin = new Thickness(0, 0, 0, 2) });
            doc.Blocks.Add(new Paragraph(new Run($"Lý do: {row.Reason}")) { Margin = new Thickness(0, 0, 0, 10) });

            var table = new Table { CellSpacing = 0, BorderBrush = Brushes.Black, BorderThickness = new Thickness(0.5) };
            foreach (var w in new[] { 34.0, 110, 220, 150, 150 })
                table.Columns.Add(new TableColumn { Width = new GridLength(w) });
            var group = new TableRowGroup();
            group.Rows.Add(Row(true, "STT", "Mã tài sản", "Tên thiết bị", "Từ tầng/phòng", "Đến tầng/phòng"));
            for (var i = 0; i < lines.Count; i++)
                group.Rows.Add(Row(false, (i + 1).ToString(), lines[i].Code, lines[i].Name, lines[i].From, lines[i].To));
            table.RowGroups.Add(group);
            doc.Blocks.Add(table);
            doc.Blocks.Add(new Paragraph(new Run($"Tổng cộng: {lines.Count} thiết bị.")) { Margin = new Thickness(0, 6, 0, 26) });

            var sign = new Table { CellSpacing = 0 };
            for (var i = 0; i < 4; i++) sign.Columns.Add(new TableColumn());
            var sg = new TableRowGroup();
            sg.Rows.Add(SignRow(FontWeights.SemiBold, "Người lập phiếu", "Bên giao", "Bên nhận", "Kế toán trưởng"));
            sg.Rows.Add(SignRow(FontWeights.Normal, "(Ký, ghi rõ họ tên)", "(Ký, ghi rõ họ tên)", "(Ký, ghi rõ họ tên)", "(Ký, ghi rõ họ tên)"));
            sg.Rows.Add(SignRow(FontWeights.Normal, "\n\n\n" + createdBy.Split('·')[0].Trim(), "\n\n\n", "\n\n\n", "\n\n\n"));
            sign.RowGroups.Add(sg);
            doc.Blocks.Add(sign);
            return doc;
        }

        private static TableRow Row(bool header, params string[] cells)
        {
            var r = new TableRow();
            foreach (var c in cells)
                r.Cells.Add(new TableCell(new Paragraph(new Run(c)) { Margin = new Thickness(4, 3, 4, 3) })
                {
                    BorderBrush = Brushes.Black, BorderThickness = new Thickness(0.5),
                    FontWeight = header ? FontWeights.SemiBold : FontWeights.Normal,
                    Background = header ? new SolidColorBrush(Color.FromRgb(0xE7, 0xF0, 0xFD)) : Brushes.White
                });
            return r;
        }

        private static TableRow SignRow(FontWeight weight, params string[] cells)
        {
            var r = new TableRow();
            foreach (var c in cells)
                r.Cells.Add(new TableCell(new Paragraph(new Run(c)) { TextAlignment = TextAlignment.Center, Margin = new Thickness(0) }) { FontWeight = weight });
            return r;
        }
    }
}
