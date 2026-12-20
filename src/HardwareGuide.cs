namespace Watts;

sealed partial class PanelWindow
{
    // One temporary worksheet per visit. Never write a tariff, baseline or bill
    // from this dialog. SaveOptions remains the only settings commit path.
    TextBox[] guideInputs = Array.Empty<TextBox>();

    void ShowHardwareGuide()
    {
        if (calibrating) return;
        calibrating = true;
        foreach (UIElement child in root.Children) child.IsEnabled = false;
        overlay = Put(root, new Canvas { Background = B("80203049") }, 0, 0, W, Ht);
        var sheet = Card(overlay, 66, 54, 720, 636);
        Label(sheet, "其他硬件怎么填", 26, 19, 20, Ink, true);
        Put(sheet, IconBtn("\uE8BB", "关闭填写参考", CancelCal), 658, 14, 38, 38);

        var tabs = Put(sheet, new ContentControl(), 24, 63, 354, 36);
        var original = ParseNumber(otherBox, 0, 80, 2, out int originalCentiW)
            ? $"当前输入  {originalCentiW / 100m:0.##} W" : "当前输入有误";
        Right(sheet, original, 399, 71, 291, 13, Mid, true);
        var body = Put(sheet, new Canvas(), 24, 110, 672, 439);
        Rule(sheet, 24, 551, 672);
        var total = Label(sheet, "", 26, 563, 16, Ink, true);
        var caption = Label(sheet, "", 26, 591, 12.5, Mid);
        var close = Put(sheet, Btn("取消", CancelCal, "放弃试算，保留原输入", Soft, Mid, 18), 431, 570, 91, 40);
        var action = Put(sheet, Btn("", () => { }, radius: 19, font: 14), 533, 570, 161, 40);
        action.Background = B("0874EF");
        action.Foreground = B("FFFFFF");

        string[] fields =
        {
            "主板、内存与板内损耗", "笔记本内屏", "硬盘与存储", "散热、网络、音频与灯效",
            "采集卡与扩展卡", "电脑供电的便携屏", "其他电脑供电的 USB 外设"
        };
        string[] hints =
        {
            "芯片组、内存条、供电转换等",
            "按常用亮度估算，关屏时可近似填 0",
            "按读写时间加权，多块盘先合计",
            "风扇、水泵、无线网卡、扬声器、RGB 等",
            "仅计卡本身从 USB 或 PCIe 取得的功率",
            "仅计由电脑供电的部分，独立插墙填 0",
            "键鼠、摄像头、耳放、移动硬盘、手机充电等"
        };
        guideInputs = fields.Select(name => Input("", name + "，瓦")).ToArray();
        int section = 0, sum = 0;
        bool valid = false;
        var origin = "";
        bool filling = false;
        void Recalculate()
        {
            if (section != 1)
            {
                action.Content = "去分项试算";
                action.IsEnabled = true;
                total.Text = "12 W 是整栏初值";
                caption.Text = "已有电表校准值时，不要再叠加当时已连接的设备。";
                total.Foreground = B(Ink); caption.Foreground = B(Mid);
                Accessible(action, "去分项试算");
                return;
            }
            int value = 0, nonEmpty = 0;
            string? problem = null;
            foreach (var box in guideInputs)
            {
                if (string.IsNullOrWhiteSpace(box.Text)) { box.Background = B(Soft); continue; }
                bool good = ParseNumber(box, 0, 80, 2, out int part);
                box.Background = B(good ? Soft : Honey);
                if (!good) problem = "每项限 0 到 80 W，最多两位小数。";
                else { value += part; nonEmpty++; }
            }
            if (problem == null && value > 8000) problem = "合计超过 80 W，请核对重复项或改用外部电表。";
            sum = value;
            valid = problem == null && nonEmpty > 0;
            action.Content = "填回其他硬件";
            action.IsEnabled = valid;
            Accessible(action, "填回其他硬件，返回设置后另行保存");
            total.Text = problem == null ? $"试算合计  {sum / 100m:0.##} W" : "请检查输入";
            total.Foreground = B(problem == null ? Blue : Orange);
            caption.Text = problem ?? (nonEmpty == 0 ? "填入各项平均功率，或先选一个算例。" :
                $"{origin}填回将替换原值，点击保存设置后生效。");
            caption.Foreground = B(problem == null ? Mid : Orange);
        }

        foreach (var box in guideInputs)
        {
            box.TextChanged += (_, _) =>
            {
                if (filling) return;
                origin = "";
                Recalculate();
            };
        }
        void Fill(string mark, params int[] watts)
        {
            filling = true;
            for (int i = 0; i < guideInputs.Length; i++)
                guideInputs[i].Text = i < watts.Length ? watts[i].ToString() : "";
            filling = false;
            origin = mark;
            Recalculate();
        }
        void Line(int index, string tag, string title, string detail, string fg, string bg)
        {
            double top = 60 + index * 62;
            Put(body, Badge(tag, fg, bg, 12), 2, top + 8, 77, 26);
            Label(body, title, 96, top, 14.1, Ink, true);
            Label(body, detail, 96, top + 24, 12.5, Mid);
            if (index < 5) Rule(body, 95, top + 53, 570);
        }
        void Summary(string message)
        {
            Put(body, Box(null, LightBlue, 12), 0, 1, 672, 43);
            Label(body, message, 14, 12, 13.3, Blue, true);
        }
        void Show(int pageIndex)
        {
            section = pageIndex;
            body.Children.Clear();
            tabs.Content = Seg(new[] { "计入哪些", "分项试算", "功率举例" }, section, Show, 354, 36, 13.4);
            if (section == 0)
            {
                Summary("只填由电脑供电、尚未计入 CPU 封装或独显读数的平均功率，单位为 W。");
                Line(0, "计入", "内屏与机内硬件", "笔记本屏幕、主板、内存、硬盘、风扇、水泵、网卡、音频、背光和板内损耗。", Mint, Sea);
                Line(1, "看供电", "外接显示器", "电脑通过 USB-C 供电的便携屏计入。独立插电或给电脑反向供电的屏幕单列。", Blue, LightBlue);
                Line(2, "看供电", "采集卡、扩展卡与游戏主机", "电脑供电的 USB 或 PCIe 卡计入。独立供电的采集盒、游戏主机不加。", Blue, LightBlue);
                Line(3, "看供电", "USB 外设与扩展坞", "键鼠、移动硬盘、摄像头、手机充电等，只加电脑承担的部分。整坞与下游只算一次。", Blue, LightBlue);
                Line(4, "不重复", "已计量的芯片、电池充电与电源损耗", "核显通常已含在封装内。独显、电池充电、适配器或台式电源损耗由程序另行计算。", Orange, Honey);
                Line(5, "用差额", "电池放电实测或外部电表可用时", "此时按整机减去已知分项显示差额。固定值仅用于分项估算，不再额外相加。", Plum, Soft);
            }
            else if (section == 1)
            {
                Label(body, "载入算例", 2, 8, 13.5, Mid, true);
                Put(body, Btn("笔记本", () => Fill("笔记本示例。", 5, 4, 1, 2, 0, 0, 0),
                    "演示笔记本 12 W，替换试算表", LightBlue, Blue, 14), 87, 2, 97, 32);
                Put(body, Btn("双屏采集", () => Fill("双屏采集示例。", 7, 6, 1, 3, 2, 0, 1),
                    "演示内屏开启、外屏插墙、USB 采集，替换试算表", LightBlue, Blue, 14), 194, 2, 110, 32);
                Put(body, Btn("台式机", () => Fill("台式机示例。", 16, 0, 4, 5, 0, 0, 2),
                    "演示独立插电屏幕的台式机，替换试算表", LightBlue, Blue, 14), 314, 2, 97, 32);
                Put(body, Btn("清空", () => Fill(""), "清空试算，不改动设置", Soft, Mid, 14), 587, 2, 85, 32);
                Label(body, "数值仅供演示。空白按 0 处理，合计会替换原值，不要再加 12 W。", 2, 45, 12.7, Orange);
                for (int i = 0; i < fields.Length; i++)
                {
                    double y = 82 + i * 48;
                    Label(body, fields[i], 2, y + 6, 13.5, Ink, true);
                    Label(body, hints[i], 190, y + 7, 12.4, Mid);
                    Put(body, guideInputs[i], 545, y, 92, 33);
                    Label(body, "W", 648, y + 7, 13, Muted, true);
                    if (i < fields.Length - 1) Rule(body, 0, y + 40, 671);
                }
                Label(body, "独立插墙的外屏或游戏主机另算电费。试算表只回填合计，分项不会保存。", 2, 419, 12.1, Muted);
            }
            else
            {
                Summary("优先用常用场景的平均读数。型号示例只能帮助判断量级，最大功率不能直接当平均值。");
                Line(0, "内屏", "亮度、刷新率和画面都会影响功耗", "可在负载稳定时比较亮屏和关屏，扣掉 CPU 与独显的功率变化。亮度百分比不能直接换算瓦数。", Mint, Sea);
                Line(1, "采集卡", "两款采集卡的规格上限不同", "美乐威 USB Capture HDMI Gen 2 约 2.5 W，Pro Capture HDMI 4K Plus 约 8.08 W，均为最大值。", Blue, LightBlue);
                Line(2, "外接屏", "先判定电源方向，再看参数", "华硕 MB16AC 规格小于 8 W。若由电脑供电则计入。戴尔 P2725H 独立插电时本栏填 0。", Blue, LightBlue);
                Line(3, "盘与风扇", "空闲、读写和转速会改变功率", "三星 990 PRO 1 TB 空闲约 0.05 W、读取约 5.4 W。猫头鹰 NF-A12x25 FLX 典型值 1.32 W。", Mint, Sea);
                Line(4, "USB 表", "实测电压 × 实测电流", "例如 5 V × 0.40 A ≈ 2 W。接口标称 5 V / 1 A 只表示供电规格，不能直接填 5 W。", Plum, Soft);
                Line(5, "按时长", "间歇使用时按时间加权", "例如采集卡工作 2 小时耗 4 W，断电 6 小时。覆盖这 8 小时的平均值为 1 W。", Plum, Soft);
            }
            Recalculate();
        }
        action.Click += (_, _) =>
        {
            if (section != 1) { Show(1); guideInputs[0].Focus(); return; }
            if (!valid) return;
            var value = (sum / 100m).ToString("F2");
            if (!ParseNumber(otherBox, 0, 80, 2, out int old) || old != sum) otherBox.Text = value;
            CancelCal();
            otherBox.Focus();
            Notice($"已填入 {value} W，点击“保存设置”后生效。");
        };
        Show(0);
        close.Focus();
    }
}
