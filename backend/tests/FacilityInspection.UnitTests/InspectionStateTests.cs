using FacilityInspection.Domain.Common;
using FacilityInspection.Domain.Inspections;

namespace FacilityInspection.UnitTests;

public class InspectionStateTests
{
    [Fact]
    public void Start_creates_empty_result_snapshots_and_bumps_revision()
    {
        var (inspection, template, operatorId) = TestData.StartedInspection();

        Assert.Equal(InspectionStatus.InProgress, inspection.Status);
        Assert.Equal(operatorId, inspection.PerformedByOperatorId);
        Assert.Equal(2, inspection.Revision);
        Assert.Equal(template.Items.Count, inspection.Results.Count);
        var pressure = inspection.Results.Single(r => r.ItemName == "吐出圧力");
        Assert.Equal(0.60m, pressure.MinimumValueSnapshot);
        Assert.Equal(0.80m, pressure.MaximumValueSnapshot);
    }

    [Fact]
    public void Resume_by_same_operator_is_noop()
    {
        var (inspection, template, operatorId) = TestData.StartedInspection();
        var changed = inspection.StartOrResume(operatorId, template.Items, TestData.Id, TestData.Now);
        Assert.False(changed);
        Assert.Equal(2, inspection.Revision);
    }

    [Fact]
    public void Start_by_other_operator_is_rejected()
    {
        var (inspection, template, _) = TestData.StartedInspection();
        var ex = Assert.Throws<DomainException>(() => inspection.StartOrResume(TestData.Id(), template.Items, TestData.Id, TestData.Now));
        Assert.Equal(DomainErrorCodes.NotAssigned, ex.Code);
    }

    [Fact]
    public void CancelStart_returns_to_NotStarted_and_drops_empty_snapshot()
    {
        var (inspection, template, operatorId) = TestData.StartedInspection();
        var removed = inspection.CancelStart(TestData.Now);

        Assert.Equal(template.Items.Count, removed.Count);
        Assert.Equal(InspectionStatus.NotStarted, inspection.Status);
        Assert.Null(inspection.PerformedByOperatorId);
        Assert.Null(inspection.StartedAtUtc);
        Assert.Empty(inspection.Results);
        Assert.Equal(3, inspection.Revision);

        // もう一度開始できる
        Assert.True(inspection.StartOrResume(operatorId, template.Items, TestData.Id, TestData.Now));
        Assert.Equal(template.Items.Count, inspection.Results.Count);
    }

    [Fact]
    public void CancelStart_is_rejected_after_input()
    {
        var (inspection, template, _) = TestData.StartedInspection();
        inspection.SaveDraft(TestData.AllFilled(template), TestData.Now);
        Assert.Throws<InvalidStateTransitionException>(() => inspection.CancelStart(TestData.Now));
        Assert.Equal(InspectionStatus.InProgress, inspection.Status);
    }

    [Fact]
    public void CancelStart_is_rejected_after_return()
    {
        var (inspection, template, operatorId) = TestData.StartedInspection();
        inspection.SaveDraft(TestData.AllFilled(template), TestData.Now);
        inspection.Complete(template.ActiveItems, TestData.Now);
        inspection.Return("再測定してください。", TestData.Now);
        inspection.StartOrResume(operatorId, template.Items, TestData.Id, TestData.Now);
        Assert.Throws<InvalidStateTransitionException>(() => inspection.CancelStart(TestData.Now));
    }

    [Fact] // D-01, AC-08
    public void Full_happy_path_NotStarted_to_Approved()
    {
        var (inspection, template, _) = TestData.StartedInspection();
        inspection.SaveDraft(TestData.AllFilled(template), TestData.Now);
        inspection.Complete(template.ActiveItems, TestData.Now);
        Assert.Equal(InspectionStatus.Completed, inspection.Status);

        inspection.Approve(TestData.Now);
        Assert.Equal(InspectionStatus.Approved, inspection.Status);
        Assert.NotNull(inspection.ReviewedAtUtc);
    }

    [Fact] // AC-08: Completed→Returned→InProgress
    public void Returned_can_be_resumed_and_keeps_results()
    {
        var (inspection, template, operatorId) = TestData.StartedInspection();
        inspection.SaveDraft(TestData.AllFilled(template), TestData.Now);
        inspection.Complete(template.ActiveItems, TestData.Now);
        inspection.Return("測定条件を確認してください。", TestData.Now);
        Assert.Equal(InspectionStatus.Returned, inspection.Status);

        Assert.True(inspection.StartOrResume(operatorId, template.Items, TestData.Id, TestData.Now));
        Assert.Equal(InspectionStatus.InProgress, inspection.Status);
        Assert.Equal(0.7m, inspection.Results.Single(r => r.ItemName == "吐出圧力").NumericValue);
    }

    [Fact] // D-02
    public void Approved_cannot_be_restarted()
    {
        var (inspection, template, operatorId) = TestData.StartedInspection();
        inspection.SaveDraft(TestData.AllFilled(template), TestData.Now);
        inspection.Complete(template.ActiveItems, TestData.Now);
        inspection.Approve(TestData.Now);

        Assert.Throws<InvalidStateTransitionException>(() => inspection.StartOrResume(operatorId, template.Items, TestData.Id, TestData.Now));
        Assert.Throws<InvalidStateTransitionException>(() => inspection.Return("x", TestData.Now));
    }

    [Fact]
    public void Approve_requires_completed()
    {
        var (inspection, _, _) = TestData.StartedInspection();
        Assert.Throws<InvalidStateTransitionException>(() => inspection.Approve(TestData.Now));
    }

    [Theory] // D-03
    [InlineData("")]
    [InlineData("   ")]
    public void Return_reason_is_required(string reason)
    {
        var (inspection, template, _) = TestData.StartedInspection();
        inspection.SaveDraft(TestData.AllFilled(template), TestData.Now);
        inspection.Complete(template.ActiveItems, TestData.Now);
        Assert.Throws<DomainException>(() => inspection.Return(reason, TestData.Now));
    }

    [Fact] // D-03
    public void Return_reason_over_500_is_rejected_and_500_is_ok()
    {
        var (inspection, template, _) = TestData.StartedInspection();
        inspection.SaveDraft(TestData.AllFilled(template), TestData.Now);
        inspection.Complete(template.ActiveItems, TestData.Now);
        Assert.Throws<DomainException>(() => inspection.Return(new string('あ', 501), TestData.Now));
        inspection.Return(new string('あ', 500), TestData.Now);
        Assert.Equal(InspectionStatus.Returned, inspection.Status);
    }

    [Fact] // D-07
    public void Draft_allows_missing_required_values()
    {
        var (inspection, template, _) = TestData.StartedInspection();
        inspection.SaveDraft(TestData.AllEmpty(template), TestData.Now);
        Assert.Equal(3, inspection.Revision);
    }

    [Fact] // D-08
    public void Complete_rejects_missing_required_values()
    {
        var (inspection, template, _) = TestData.StartedInspection();
        inspection.SaveDraft(TestData.AllEmpty(template), TestData.Now);
        var ex = Assert.Throws<RequiredItemsMissingException>(() => inspection.Complete(template.ActiveItems, TestData.Now));
        Assert.Equal(3, ex.ItemNames.Count);
        Assert.Equal(InspectionStatus.InProgress, inspection.Status);
    }

    [Fact] // D-10
    public void Draft_rejects_duplicate_item_ids()
    {
        var (inspection, template, _) = TestData.StartedInspection();
        var inputs = TestData.AllFilled(template);
        inputs.Add(inputs[0]);
        Assert.Throws<DomainException>(() => inspection.SaveDraft(inputs, TestData.Now));
    }

    [Fact] // AC-06: 欠落・余剰
    public void Draft_rejects_missing_or_extra_items()
    {
        var (inspection, template, _) = TestData.StartedInspection();
        var missing = TestData.AllFilled(template).Skip(1).ToList();
        Assert.Throws<DomainException>(() => inspection.SaveDraft(missing, TestData.Now));

        var extra = TestData.AllFilled(template);
        extra.Add(new ResultInput(TestData.Id(), true, null, null, null));
        Assert.Throws<DomainException>(() => inspection.SaveDraft(extra, TestData.Now));
    }

    [Fact]
    public void Stale_revision_is_rejected()
    {
        var (inspection, _, _) = TestData.StartedInspection();
        var ex = Assert.Throws<StaleRevisionException>(() => inspection.EnsureRevision(1));
        Assert.Equal(2, ex.ActualRevision);
        inspection.EnsureRevision(2);
    }

    [Fact]
    public void Draft_is_rejected_when_not_in_progress()
    {
        var template = TestData.PublishedTemplate();
        var inspection = new Inspection(TestData.Id(), TestData.Id(), TestData.Now);
        Assert.Throws<InvalidStateTransitionException>(() => inspection.SaveDraft(TestData.AllEmpty(template), TestData.Now));
    }

    [Theory]
    [InlineData(InspectionStatus.NotStarted, InspectionStatus.InProgress, true)]
    [InlineData(InspectionStatus.InProgress, InspectionStatus.Completed, true)]
    [InlineData(InspectionStatus.Completed, InspectionStatus.Approved, true)]
    [InlineData(InspectionStatus.Completed, InspectionStatus.Returned, true)]
    [InlineData(InspectionStatus.Returned, InspectionStatus.InProgress, true)]
    [InlineData(InspectionStatus.NotStarted, InspectionStatus.Completed, false)]
    [InlineData(InspectionStatus.InProgress, InspectionStatus.Approved, false)]
    [InlineData(InspectionStatus.Approved, InspectionStatus.InProgress, false)]
    [InlineData(InspectionStatus.Returned, InspectionStatus.Completed, false)]
    public void Transition_table(InspectionStatus from, InspectionStatus to, bool expected)
        => Assert.Equal(expected, InspectionStatusTransitions.CanTransition(from, to));

    [Fact]
    public void Schedule_change_bumps_revision_only_before_start()
    {
        var inspection = new Inspection(TestData.Id(), TestData.Id(), TestData.Now);
        inspection.MarkScheduleChanged(TestData.Now);
        Assert.Equal(2, inspection.Revision);

        var (started, _, _) = TestData.StartedInspection();
        Assert.Throws<InvalidStateTransitionException>(() => started.MarkScheduleChanged(TestData.Now));
    }
}
