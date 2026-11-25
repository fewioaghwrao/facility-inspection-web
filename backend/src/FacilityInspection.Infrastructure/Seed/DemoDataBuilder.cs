using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using FacilityInspection.Domain.AuditLogs;
using FacilityInspection.Domain.Equipments;
using FacilityInspection.Domain.Inspections;
using FacilityInspection.Domain.InspectionTemplates;
using FacilityInspection.Domain.Locations;
using FacilityInspection.Domain.Sites;

namespace FacilityInspection.Infrastructure.Seed;

/// <summary>デモデータで使う担当者（Identity ユーザーは <see cref="DemoDataSeeder"/> が作る）。</summary>
public sealed record DemoOperators(Guid Manager, Guid Inspector1, Guid Inspector2, Guid Inspector3);

/// <summary>点検結果に添付するサンプル写真（ファイルの保存は <see cref="DemoDataSeeder"/> が行う）。</summary>
public sealed record DemoPhotoPlan(
    Guid PhotoId,
    Guid InspectionId,
    Guid ResultId,
    string SampleFileName,
    string Caption,
    DateTimeOffset CapturedAtUtc);

public sealed class DemoData
{
    public List<FactorySite> Sites { get; } = [];

    public List<Location> Locations { get; } = [];

    public List<Equipment> Equipments { get; } = [];

    public List<InspectionTemplate> Templates { get; } = [];

    public List<InspectionSchedule> Schedules { get; } = [];

    public List<Inspection> Inspections { get; } = [];

    public List<DemoPhotoPlan> Photos { get; } = [];

    public List<AuditLog> AuditLogs { get; } = [];
}

/// <summary>
/// デモ用の工場・設備・点検票・予定・点検実績・操作履歴を組み立てる（DB・ファイルには触れない）。
/// 今日を中心に「過去4週間の実績＋今後2週間の予定」を作り、ダッシュボード・承認待ち・差戻し・未実施・異常の
/// どの画面にもデータが出るようにする。状態遷移はドメインのメソッドを通すので、実運用と同じ規則で作られる。
/// 乱数は固定シードのため、同じ日に実行すれば同じ内容になる。
/// </summary>
public sealed class DemoDataBuilder
{
    /// <summary>過去何日分の実績を作るか。</summary>
    public const int HistoryDays = 27;

    /// <summary>今日から何日先まで予定を作るか。</summary>
    public const int FutureDays = 14;

    private static readonly TimeSpan Jst = TimeSpan.FromHours(9);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly DateOnly _today;
    private readonly DateTimeOffset _now;
    private readonly DemoOperators _ops;
    private readonly Random _rng;
    private readonly DemoData _data = new();
    private readonly Dictionary<Guid, InspectionTemplate> _templateByEquipment = [];
    private int _photoSequence;

    private DemoDataBuilder(DateOnly today, DateTimeOffset nowUtc, DemoOperators ops, int seed)
    {
        _today = today;
        _now = nowUtc;
        _ops = ops;
        _rng = new Random(seed);
    }

    public static DemoData Build(DateOnly today, DateTimeOffset nowUtc, DemoOperators ops, int seed = 20261126)
    {
        var builder = new DemoDataBuilder(today, nowUtc, ops, seed);
        builder.BuildMasters();
        builder.BuildInspections();
        return builder._data;
    }

    // ───────────────────────── マスタ ─────────────────────────

    private Equipment _ac1 = null!, _ac2 = null!, _cwp1 = null!, _cwp2 = null!;
    private Equipment _vf1 = null!, _vf2 = null!, _dc1 = null!, _pw1 = null!;

    private void BuildMasters()
    {
        var created = At(_today.AddDays(-90), 10, 0);

        var f1 = Add(_data.Sites, new FactorySite(NewId(), "DEMO-F1", "デモ第1工場", "架空のデモ用工場（組立・塗装）", created));
        var f2 = Add(_data.Sites, new FactorySite(NewId(), "DEMO-F2", "デモ第2工場", "架空のデモ用工場（加工）", created));
        var util = Add(_data.Locations, new Location(NewId(), f1.Id, "UTIL-1F", "ユーティリティ室", "1F", "コンプレッサー・受電設備", created));
        var pumpRoom = Add(_data.Locations, new Location(NewId(), f1.Id, "PUMP-B1", "ポンプ室", "B1", null, created));
        var roof = Add(_data.Locations, new Location(NewId(), f1.Id, "ROOF", "屋上機械置場", "R", null, created));
        var f2Util = Add(_data.Locations, new Location(NewId(), f2.Id, "F2-UTIL", "第2ユーティリティ棟", "1F", null, created));
        var dustRoom = Add(_data.Locations, new Location(NewId(), f2.Id, "F2-DUST", "集じん機室", "1F", null, created));

        _ac1 = AddEquipment(util, "AC-001", "1号エアコンプレッサー", EquipmentType.AirCompressor, "デモ機械工業", "DC-37", "SN-2004-0001", new(2020, 4, 1), null, created);
        _ac2 = AddEquipment(util, "AC-002", "2号エアコンプレッサー", EquipmentType.AirCompressor, "デモ機械工業", "DC-37", "SN-2004-0002", new(2020, 4, 1), null, created);
        _cwp1 = AddEquipment(pumpRoom, "CWP-001", "冷却水ポンプA", EquipmentType.CoolingWaterPump, "サンプルポンプ製作所", "SP-80", "P19-1015", new(2019, 10, 15), null, created);
        _cwp2 = AddEquipment(pumpRoom, "CWP-002", "冷却水ポンプB", EquipmentType.CoolingWaterPump, "サンプルポンプ製作所", "SP-80", "P19-1016", new(2019, 10, 15), null, created);
        var cwp3 = AddEquipment(pumpRoom, "CWP-003", "冷却水ポンプC（予備）", EquipmentType.CoolingWaterPump, "サンプルポンプ製作所", "SP-80", "P19-1017", new(2019, 10, 15), "予備機。月1回の試運転時のみ使用", created);
        _vf1 = AddEquipment(roof, "VF-001", "屋上排気ファン1", EquipmentType.Ventilation, "架空送風機", "EF-450", "EF21-0601", new(2021, 6, 1), null, created);
        _vf2 = AddEquipment(roof, "VF-002", "屋上給気ファン1", EquipmentType.Ventilation, "架空送風機", "SF-450", "SF21-0602", new(2021, 6, 1), null, created);
        var ac3 = AddEquipment(f2Util, "AC-003", "3号エアコンプレッサー", EquipmentType.AirCompressor, "デモ機械工業", "DC-55", "SN-2207-0003", new(2022, 7, 1), "オーバーホールのため停止中", created);
        _dc1 = AddEquipment(dustRoom, "DC-001", "1号集じん機", EquipmentType.DustCollector, "デモ環境機器", "DCP-30", "DC22-0201", new(2022, 2, 1), null, created);
        _pw1 = AddEquipment(f2Util, "PW-001", "純水製造装置", EquipmentType.Other, "架空水処理", "RO-500", "RO18-0820", new(2018, 8, 20), null, created);
        var vf3 = AddEquipment(f2Util, "VF-003", "旧排気ファン", EquipmentType.Ventilation, "架空送風機", "EF-300", "EF12-0301", new(2012, 3, 1), "後継機へ更新済み", created);

        var statusChanged = At(_today.AddDays(-20), 9, 0);
        cwp3.ChangeStatus(EquipmentStatus.Suspended, statusChanged);
        ac3.ChangeStatus(EquipmentStatus.UnderMaintenance, statusChanged);
        vf3.ChangeStatus(EquipmentStatus.Retired, statusChanged);

        var published = At(_today.AddDays(-60), 10, 0);

        // 統合テストが項目名・件数を前提にしているため、AIR-COMPRESSOR-DAILY v1 の4項目は変えない
        var ac = AddTemplate("AIR-COMPRESSOR-DAILY", "エアコンプレッサー日常点検", EquipmentType.AirCompressor, 1, published,
            new("外観・異音", InspectionInputType.NormalAbnormal, null, null, null, 0, true),
            new("吐出圧力", InspectionInputType.Numeric, "MPa", 0.60m, 0.80m, 1, true, Description: "圧力計の指示値"),
            new("ドレン排出", InspectionInputType.DoneNotDone, null, null, null, 2, true),
            new("特記事項", InspectionInputType.Text, null, null, null, 3, false));

        // 次の版の下書き（点検票の版管理を試せるように。公開・使用はしていない）
        AddTemplate("AIR-COMPRESSOR-DAILY", "エアコンプレッサー日常点検", EquipmentType.AirCompressor, 2, null,
            new("外観・異音", InspectionInputType.NormalAbnormal, null, null, null, 0, true),
            new("吐出圧力", InspectionInputType.Numeric, "MPa", 0.60m, 0.80m, 1, true, Description: "圧力計の指示値"),
            new("吐出温度", InspectionInputType.Numeric, "℃", null, 95m, 2, true, Description: "v2で追加予定"),
            new("ドレン排出", InspectionInputType.DoneNotDone, null, null, null, 3, true),
            new("特記事項", InspectionInputType.Text, null, null, null, 4, false));

        var pump = AddTemplate("COOLING-PUMP-DAILY", "冷却水ポンプ日常点検", EquipmentType.CoolingWaterPump, 1, published,
            new("漏水", InspectionInputType.NormalAbnormal, null, null, null, 0, true, Description: "軸封部・配管接続部"),
            new("異音・振動", InspectionInputType.NormalAbnormal, null, null, null, 1, true),
            new("モーター温度", InspectionInputType.Numeric, "℃", null, 70m, 2, true, Description: "モーター外装の表面温度"),
            new("吐出圧力", InspectionInputType.Numeric, "MPa", 0.25m, 0.45m, 3, true),
            new("特記事項", InspectionInputType.Text, null, null, null, 4, false));

        var vent = AddTemplate("VENTILATION-WEEKLY", "換気ファン週次点検", EquipmentType.Ventilation, 1, published,
            new("異音・振動", InspectionInputType.NormalAbnormal, null, null, null, 0, true),
            new("Vベルトの張り・摩耗", InspectionInputType.NormalAbnormal, null, null, null, 1, true),
            new("フィルター清掃", InspectionInputType.DoneNotDone, null, null, null, 2, true),
            new("モーター電流", InspectionInputType.Numeric, "A", 6.0m, 12.0m, 3, true),
            new("特記事項", InspectionInputType.Text, null, null, null, 4, false));

        var dust = AddTemplate("DUST-COLLECTOR-WEEKLY", "集じん機週次点検", EquipmentType.DustCollector, 1, published,
            new("差圧", InspectionInputType.Numeric, "kPa", 0.8m, 1.8m, 0, true, Description: "フィルター前後の差圧計"),
            new("パルス噴射の動作", InspectionInputType.NormalAbnormal, null, null, null, 1, true),
            new("ダスト排出", InspectionInputType.DoneNotDone, null, null, null, 2, true),
            new("特記事項", InspectionInputType.Text, null, null, null, 3, false));

        var water = AddTemplate("PURE-WATER-WEEKLY", "純水製造装置週次点検", EquipmentType.Other, 1, published,
            new("比抵抗", InspectionInputType.Numeric, "MΩ·cm", 10m, null, 0, true),
            new("配管・接続部の漏れ", InspectionInputType.NormalAbnormal, null, null, null, 1, true),
            new("特記事項", InspectionInputType.Text, null, null, null, 2, false));

        _templateByEquipment[_ac1.Id] = ac;
        _templateByEquipment[_ac2.Id] = ac;
        _templateByEquipment[_cwp1.Id] = pump;
        _templateByEquipment[_cwp2.Id] = pump;
        _templateByEquipment[_vf1.Id] = vent;
        _templateByEquipment[_vf2.Id] = vent;
        _templateByEquipment[_dc1.Id] = dust;
        _templateByEquipment[_pw1.Id] = water;
    }

    private Equipment AddEquipment(
        Location location,
        string code,
        string name,
        EquipmentType type,
        string maker,
        string model,
        string serial,
        DateOnly installedOn,
        string? notes,
        DateTimeOffset created)
        => Add(_data.Equipments, new Equipment(NewId(), location.Id, code, name, type, created, maker, model, serial, installedOn, notes));

    private InspectionTemplate AddTemplate(
        string code,
        string name,
        EquipmentType type,
        int version,
        DateTimeOffset? publishedAt,
        params ItemDefinition[] items)
    {
        var created = At(_today.AddDays(-65), 10, 0);
        var template = new InspectionTemplate(NewId(), code, name, type, version, created);
        foreach (var item in items)
        {
            template.AddItem(NewId(), item, created);
        }

        if (publishedAt is { } at)
        {
            template.Publish(at);
            template.Activate(at);
        }

        return Add(_data.Templates, template);
    }

    // ───────────────────────── 予定・点検 ─────────────────────────

    /// <summary>1日の流れ。</summary>
    private enum Plan
    {
        NotStarted,
        Overdue,
        InProgress,
        Completed,
        Returned,
        Approved,
        ApprovedAfterReturn,
    }

    private void BuildInspections()
    {
        var daily = new (Equipment Equipment, Guid Assignee)[]
        {
            (_ac1, _ops.Inspector1), (_ac2, _ops.Inspector1), (_cwp1, _ops.Inspector2), (_cwp2, _ops.Inspector2),
        };
        var weekly = new (Equipment Equipment, Guid Assignee)[]
        {
            (_vf1, _ops.Inspector3), (_vf2, _ops.Inspector3), (_dc1, _ops.Inspector3), (_pw1, _ops.Inspector3),
        };

        // 週次は今日と同じ曜日に置く（今日が週末なら月曜）。今日の画面に必ず週次の点検が出るようにするため
        var weeklyDay = IsWeekday(_today) ? _today.DayOfWeek : DayOfWeek.Monday;

        // 差戻し中・期限切れ・差戻しを経た承認を、わかりやすい位置に固定で置く
        var special = new Dictionary<(Guid, DateOnly), Plan>
        {
            [(_ac2.Id, PreviousWeekday(_today, 2))] = Plan.Returned,
            [(_cwp1.Id, PreviousWeekday(_today, 4))] = Plan.Returned,
            [(_cwp2.Id, PreviousWeekday(_today, 6))] = Plan.Overdue,
            [(_ac1.Id, PreviousWeekday(_today, 10))] = Plan.ApprovedAfterReturn,
            [(_cwp2.Id, PreviousWeekday(_today, 15))] = Plan.ApprovedAfterReturn,
            [(_vf2.Id, _today.AddDays(-7))] = Plan.Overdue,
        };

        for (var date = _today.AddDays(-HistoryDays); date <= _today.AddDays(FutureDays); date = date.AddDays(1))
        {
            if (IsWeekday(date) || date == _today)
            {
                for (var i = 0; i < daily.Length; i++)
                {
                    AddInspection(date, daily[i].Equipment, daily[i].Assignee, i, special);
                }
            }

            if (date.DayOfWeek == weeklyDay)
            {
                for (var i = 0; i < weekly.Length; i++)
                {
                    AddInspection(date, weekly[i].Equipment, weekly[i].Assignee, i + daily.Length, special);
                }
            }
        }

        CancelOneFutureSchedule();
    }

    private void AddInspection(DateOnly date, Equipment equipment, Guid assignee, int slot, Dictionary<(Guid, DateOnly), Plan> special)
    {
        var template = _templateByEquipment[equipment.Id];
        var plan = special.TryGetValue((equipment.Id, date), out var fixedPlan) ? fixedPlan : DefaultPlan(date, equipment);

        // 予定は実施日の約2週間前（今後の予定は数日前）に管理者が登録した扱い
        var createdAt = Earliest(At(date.AddDays(-14), 17, 0), At(_today.AddDays(-3), 17, 0));
        var schedule = new InspectionSchedule(NewId(), date, equipment.Id, template.Id, assignee, null, date, createdAt);
        var inspection = new Inspection(NewId(), schedule.Id, createdAt);
        _data.Schedules.Add(schedule);
        _data.Inspections.Add(inspection);
        Audit(createdAt, _ops.Manager, AuditActionType.Create, AuditEntityType.InspectionSchedule, schedule.Id, null,
            new { scheduledDate = date.ToString("yyyy-MM-dd"), equipment.EquipmentCode, template.TemplateCode });

        if (plan is Plan.NotStarted or Plan.Overdue)
        {
            return;
        }

        // 1日の作業は 8:30 から設備ごとに順に回る
        var timeline = new Timeline(At(date, 8, 30).AddMinutes((slot * 25) + _rng.Next(0, 15)));
        var start = timeline.Next(0);
        var photoAt = timeline.Next(_rng.Next(4, 9));
        var done = timeline.Next(_rng.Next(12, 30));
        DateTimeOffset? returned = null, resumed = null, redone = null, approved = null;
        switch (plan)
        {
            case Plan.InProgress:
                timeline.Truncate(photoAt);
                break;
            case Plan.Returned:
                returned = timeline.NextDay(_rng.Next(10, 15), _rng.Next(0, 59));
                break;
            case Plan.ApprovedAfterReturn:
                returned = timeline.NextDay(_rng.Next(10, 12), _rng.Next(0, 59));
                resumed = timeline.Next(_rng.Next(90, 240));
                redone = timeline.Next(_rng.Next(10, 25));
                approved = timeline.NextDay(_rng.Next(10, 16), _rng.Next(0, 59));
                break;
            case Plan.Approved:
                approved = timeline.NextDay(_rng.Next(10, 17), _rng.Next(0, 59));
                break;
        }

        // 承認が「今」より後になる直近の分は、承認待ちのまま残す
        if (plan == Plan.Approved && approved > _now.AddMinutes(-2))
        {
            plan = Plan.Completed;
            approved = null;
            timeline.Truncate(done);
        }

        // 今日の分は「今」より未来にならないよう、全体を前へずらす
        var shift = timeline.ShiftToBefore(_now.AddMinutes(-2));
        start -= shift;
        photoAt -= shift;
        done -= shift;
        returned -= shift;
        resumed -= shift;
        redone -= shift;
        approved -= shift;

        inspection.StartOrResume(assignee, template.Items, NewId, start);
        Audit(start, assignee, AuditActionType.InspectionStart, AuditEntityType.Inspection, inspection.Id,
            new { Status = InspectionStatus.NotStarted }, new { inspection.Status, inspection.Revision });

        var abnormalItem = plan == Plan.InProgress ? null : PickAbnormalItem(inspection, plan, date);
        var inputs = inspection.Results
            .OrderBy(r => r.DisplayOrder)
            .Select(r => MakeInput(r, abnormalItem == r.Id, partial: plan == Plan.InProgress))
            .ToList();
        inspection.SaveDraft(inputs, plan == Plan.InProgress ? photoAt : done);
        PlanPhotos(inspection, equipment, assignee, abnormalItem, photoAt);

        if (plan == Plan.InProgress)
        {
            Audit(photoAt, assignee, AuditActionType.DraftSave, AuditEntityType.Inspection, inspection.Id, null,
                new { inspection.Revision, items = inputs.Count });
            return;
        }

        Complete(inspection, template, assignee, done);
        if (returned is { } returnedAt)
        {
            var reason = ReturnReasons[_rng.Next(ReturnReasons.Length)];
            inspection.Return(reason, returnedAt);
            Audit(returnedAt, _ops.Manager, AuditActionType.ReturnForCorrection, AuditEntityType.Inspection, inspection.Id,
                new { Status = InspectionStatus.Completed }, new { inspection.Status, inspection.Revision }, reason);
        }

        if (resumed is { } resumedAt && redone is { } redoneAt)
        {
            inspection.StartOrResume(assignee, template.Items, NewId, resumedAt);
            Audit(resumedAt, assignee, AuditActionType.InspectionResume, AuditEntityType.Inspection, inspection.Id,
                new { Status = InspectionStatus.Returned }, new { inspection.Status, inspection.Revision });

            // 差戻しへの対応として、特記事項に修正内容を残す
            var fixedInputs = inspection.Results
                .OrderBy(r => r.DisplayOrder)
                .Select(r => r.InputType == InspectionInputType.Text
                    ? new ResultInput(r.InspectionTemplateItemId, null, null, "指摘の項目を再確認し、測定値を記入し直した。", null)
                    : new ResultInput(r.InspectionTemplateItemId, r.CheckValue, r.NumericValue, r.TextValue, r.Comment))
                .ToList();
            inspection.SaveDraft(fixedInputs, redoneAt);
            Complete(inspection, template, assignee, redoneAt);
        }

        if (approved is { } approvedAt)
        {
            inspection.Approve(approvedAt);
            Audit(approvedAt, _ops.Manager, AuditActionType.Approve, AuditEntityType.Inspection, inspection.Id,
                new { Status = InspectionStatus.Completed }, new { inspection.Status, inspection.Revision });
        }
    }

    private Plan DefaultPlan(DateOnly date, Equipment equipment)
    {
        if (date > _today)
        {
            return Plan.NotStarted;
        }

        if (date == _today)
        {
            // 今日：1号機は入力途中、冷却水ポンプAは完了済み、ほかはこれから
            if (equipment.Id == _ac1.Id)
            {
                return Plan.InProgress;
            }

            return equipment.Id == _cwp1.Id || equipment.Id == _vf1.Id ? Plan.Completed : Plan.NotStarted;
        }

        // 直近3日は承認待ちを多めに残す（承認待ち一覧・ダッシュボード用）
        var age = _today.DayNumber - date.DayNumber;
        if (age <= 3)
        {
            return _rng.NextDouble() < 0.75 ? Plan.Completed : Plan.Approved;
        }

        return Plan.Approved;
    }

    private void Complete(Inspection inspection, InspectionTemplate template, Guid assignee, DateTimeOffset at)
    {
        inspection.Complete(template.ActiveItems, at);
        Audit(at, assignee, AuditActionType.InspectionComplete, AuditEntityType.Inspection, inspection.Id,
            new { Status = InspectionStatus.InProgress },
            new { inspection.Status, inspection.Revision, abnormalCount = inspection.Results.Count(r => r.IsAbnormal) });
    }

    private void CancelOneFutureSchedule()
    {
        // 次週の純水製造装置の点検を取消（取消済みの予定の表示確認用）
        var target = _data.Schedules
            .Where(s => s.EquipmentId == _pw1.Id && s.ScheduledDate > _today.AddDays(3))
            .OrderBy(s => s.ScheduledDate)
            .FirstOrDefault();
        if (target is null)
        {
            return;
        }

        var at = _now.AddDays(-1);
        target.Cancel(InspectionStatus.NotStarted, at);
        Audit(at, _ops.Manager, AuditActionType.Cancel, AuditEntityType.InspectionSchedule, target.Id, null,
            new { scheduledDate = target.ScheduledDate.ToString("yyyy-MM-dd"), isCancelled = true }, "装置の定期整備と重なるため");
    }

    // ───────────────────────── 結果の値 ─────────────────────────

    /// <summary>項目ごとの「普段の値」と「異常時の値」の範囲。</summary>
    private sealed record NumericProfile(decimal NormalMin, decimal NormalMax, decimal AbnormalMin, decimal AbnormalMax, int Decimals);

    private static readonly Dictionary<string, NumericProfile> Numeric = new()
    {
        ["吐出圧力|MPa|0.60"] = new(0.64m, 0.76m, 0.82m, 0.88m, 2),
        ["吐出圧力|MPa|0.25"] = new(0.30m, 0.40m, 0.19m, 0.23m, 2),
        ["モーター温度"] = new(46m, 62m, 71m, 78m, 1),
        ["モーター電流"] = new(8.5m, 10.8m, 12.3m, 13.4m, 1),
        ["差圧"] = new(1.0m, 1.5m, 1.9m, 2.3m, 2),
        ["比抵抗"] = new(12m, 17.5m, 7m, 9.5m, 1),
    };

    private static readonly Dictionary<string, string> AbnormalComments = new()
    {
        ["外観・異音"] = "運転中に「カタカタ」という異音あり。ベルトカバー付近。",
        ["吐出圧力|MPa|0.60"] = "設定圧力を超えている。圧力スイッチの点検を依頼。",
        ["吐出圧力|MPa|0.25"] = "吐出圧力が低い。ストレーナーの詰まりを確認予定。",
        ["ドレン排出"] = "自動ドレンが作動せず。手動で排出し、保全へ連絡。",
        ["漏水"] = "軸封部から1滴/秒程度の漏れ。受け皿を設置。",
        ["異音・振動"] = "軸受付近の振動が普段より大きい。",
        ["モーター温度"] = "モーター外装が熱い。負荷電流を確認中。",
        ["Vベルトの張り・摩耗"] = "Vベルトにひび割れあり。交換部品を手配。",
        ["フィルター清掃"] = "高所作業車の手配が間に合わず未実施。",
        ["モーター電流"] = "定格を超える電流。ダンパー開度を確認する。",
        ["差圧"] = "差圧が上昇。フィルターの目詰まりの可能性。",
        ["パルス噴射の動作"] = "一部の電磁弁が動作していない。",
        ["ダスト排出"] = "ロータリーバルブ停止のため排出できず。",
        ["比抵抗"] = "比抵抗が低下。イオン交換樹脂の交換時期。",
        ["配管・接続部の漏れ"] = "RO膜ハウジングの接続部からにじみあり。",
    };

    private static readonly string[] NormalNotes =
    [
        "特記事項なし。",
        "周辺を清掃した。",
        "ドレン量はいつもどおり。",
        "前日の指摘箇所に異常なし。",
    ];

    private static readonly string[] ReturnReasons =
    [
        "異常項目の写真を追加してください。",
        "吐出圧力の値が前回と大きく違います。再測定して記入してください。",
        "異常時の処置内容をコメントに記入してください。",
    ];

    private Guid? PickAbnormalItem(Inspection inspection, Plan plan, DateOnly date)
    {
        // 差戻し（中・済み）と今日完了した分は必ず異常を1件（理由・ダッシュボードと結び付けるため）、ほかは約8%
        var forced = plan is Plan.Returned or Plan.ApprovedAfterReturn || (date == _today && plan == Plan.Completed);
        if (!forced && _rng.NextDouble() >= 0.08)
        {
            return null;
        }

        var candidates = inspection.Results.Where(r => r.InputType != InspectionInputType.Text).ToList();
        return candidates[_rng.Next(candidates.Count)].Id;
    }

    private ResultInput MakeInput(InspectionResult result, bool abnormal, bool partial)
    {
        var itemId = result.InspectionTemplateItemId;

        // 入力途中：前半の項目だけ入力済み
        if (partial && result.DisplayOrder >= 2)
        {
            return new ResultInput(itemId, null, null, null, null);
        }

        var key = ProfileKey(result);
        var comment = abnormal && AbnormalComments.TryGetValue(key, out var c) ? c : null;
        switch (result.InputType)
        {
            case InspectionInputType.NormalAbnormal:
            case InspectionInputType.DoneNotDone:
                return new ResultInput(itemId, !abnormal, null, null, comment);
            case InspectionInputType.Numeric:
                var p = Numeric[key];
                var value = abnormal ? Between(p.AbnormalMin, p.AbnormalMax, p.Decimals) : Between(p.NormalMin, p.NormalMax, p.Decimals);
                return new ResultInput(itemId, null, value, null, comment);
            default:
                var note = _rng.NextDouble() < 0.25 ? NormalNotes[_rng.Next(NormalNotes.Length)] : null;
                return new ResultInput(itemId, null, null, note, null);
        }
    }

    private static string ProfileKey(InspectionResult r) =>
        r.ItemName == "吐出圧力"
            ? $"吐出圧力|{r.Unit}|{r.MinimumValueSnapshot?.ToString("0.00", CultureInfo.InvariantCulture)}"
            : r.ItemName;

    private decimal Between(decimal min, decimal max, int decimals)
    {
        var v = min + ((max - min) * (decimal)_rng.NextDouble());
        return decimal.Round(v, decimals);
    }

    // ───────────────────────── 写真 ─────────────────────────

    private void PlanPhotos(Inspection inspection, Equipment equipment, Guid assignee, Guid? abnormalItem, DateTimeOffset capturedAt)
    {
        var sample = equipment.EquipmentType switch
        {
            EquipmentType.AirCompressor => "compressor",
            EquipmentType.CoolingWaterPump => "pump",
            EquipmentType.Ventilation => "ventilation",
            _ => null,
        };
        if (sample is null)
        {
            return;
        }

        // 異常の項目には必ず、それ以外も外観の写真を付けることがある（週次の換気ファンは回数が少ないので多めに）
        var first = inspection.Results.OrderBy(r => r.DisplayOrder).First();
        var normalPhotoRate = equipment.EquipmentType == EquipmentType.Ventilation ? 0.5 : 0.10;
        var target = abnormalItem is { } id ? inspection.Results.Single(r => r.Id == id)
            : _rng.NextDouble() < normalPhotoRate ? first
            : null;
        if (target is null)
        {
            return;
        }

        var file = $"{sample}-{(_photoSequence++ % 2) + 1}.jpg";
        var caption = target.IsAbnormal ? $"{target.ItemName}の状況" : $"{equipment.Name}の外観";
        var photoId = Guid.CreateVersion7(capturedAt);
        _data.Photos.Add(new DemoPhotoPlan(photoId, inspection.Id, target.Id, file, caption, capturedAt));
        Audit(capturedAt, assignee, AuditActionType.PhotoAdded, AuditEntityType.InspectionPhoto, photoId, null,
            new { inspectionId = inspection.Id, resultId = target.Id, caption });
    }

    // ───────────────────────── 共通 ─────────────────────────

    private void Audit(
        DateTimeOffset at,
        Guid operatorId,
        AuditActionType action,
        AuditEntityType entityType,
        Guid? entityId,
        object? before,
        object? after,
        string? reason = null)
    {
        _data.AuditLogs.Add(new AuditLog(
            Guid.CreateVersion7(at),
            at,
            operatorId,
            action,
            entityType,
            entityId,
            before is null ? null : JsonSerializer.Serialize(before, JsonOptions),
            after is null ? null : JsonSerializer.Serialize(after, JsonOptions),
            reason,
            succeeded: true,
            correlationId: "demo-seed"));
    }

    private static T Add<T>(List<T> list, T item)
    {
        list.Add(item);
        return item;
    }

    private static Guid NewId() => Guid.CreateVersion7();

    private static bool IsWeekday(DateOnly d) => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

    /// <summary>今日から数えて n 日以上前の、最も近い平日。</summary>
    private static DateOnly PreviousWeekday(DateOnly today, int n)
    {
        var d = today.AddDays(-n);
        while (!IsWeekday(d))
        {
            d = d.AddDays(-1);
        }

        return d;
    }

    /// <summary>業務タイムゾーン（JST）の日時を UTC で返す。</summary>
    private static DateTimeOffset At(DateOnly date, int hour, int minute) =>
        new DateTimeOffset(date.ToDateTime(new TimeOnly(hour, minute)), Jst).ToUniversalTime();

    private static DateTimeOffset Earliest(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    /// <summary>1件の点検で起きる出来事の時刻を、順番が崩れないように積み上げる。</summary>
    private sealed class Timeline(DateTimeOffset start)
    {
        private DateTimeOffset _cursor = start;

        public DateTimeOffset Last { get; private set; } = start;

        public DateTimeOffset Next(int minutes)
        {
            _cursor = _cursor.AddMinutes(minutes);
            Last = _cursor;
            return _cursor;
        }

        /// <summary>翌日（土日は飛ばす）の指定時刻（JST）。</summary>
        public DateTimeOffset NextDay(int hour, int minute)
        {
            var date = DateOnly.FromDateTime(_cursor.ToOffset(Jst).DateTime).AddDays(1);
            while (!IsWeekday(date))
            {
                date = date.AddDays(1);
            }

            _cursor = At(date, hour, minute);
            Last = _cursor;
            return _cursor;
        }

        public void Truncate(DateTimeOffset last) => Last = last;

        /// <summary>最後の出来事が <paramref name="limit"/> より後なら、全体をずらす量を返す。</summary>
        public TimeSpan ShiftToBefore(DateTimeOffset limit) => Last > limit ? Last - limit : TimeSpan.Zero;
    }
}
