using AI_Primitive;
using Syncfusion.Maui.AIAssistView;

namespace AI_Primitive;

public partial class MainPage : ContentPage
{
    Action<bool>? pending;

    public MainPage()
    {
        InitializeComponent();
        var view = (TravelPlannerViewModel)BindingContext;

        view.Reset += () =>
        {
            activity.Clear();
            HideApproval();
            toolHost.Content = null;
            trace.Trace = null;
            trace.IsVisible = false;
        };
        view.ActivityChanged += item =>
        {
            activity.Clear();
            activity.RenderActivityMessage(item, (part, action, payload) => view.Status = $"Action: {action}");
        };
        view.ToolCallReady += call =>
        {
            var card = new ToolCallCardView();
            toolHost.Content = card; // attach first, then bind
            card.BindToToolCallPart(call);
        };
        view.ApprovalNeeded += (call, decide) =>
        {
            pending = decide;

            var card = new ToolApprovalCardView
            {
                HorizontalOptions = LayoutOptions.Fill,
                VerticalOptions = LayoutOptions.Start
            };

            approvalPanel.IsVisible = true;
            approvalHost.Content = card;

            call.State = ToolCallCardState.AwaitingApproval;

            approvalTitle.Text =
                $"Approval needed: {call.DisplayName} ({call.ApprovalRisk} risk)";

            approvalDetails.Text = call.ApprovalReason;

            card.BindToApprovalRequest(
                call,
                new List<ApprovalScope> { ApprovalScope.Once },
                120,
                (result, scope, reason) => Dispatcher.Dispatch(() =>
                {
                    if (pending == decide)
                        Finish(result == ApprovalResult.Approved);
                }));

            approvalHost.InvalidateMeasure();
            approvalPanel.InvalidateMeasure();
        };
        view.TraceChanged += run =>
        {
            trace.Trace = run;
            trace.IsVisible = run is not null;
        };
    }

    void OnApprove(object? sender, EventArgs e) => Finish(true);
    void OnDeny(object? sender, EventArgs e) => Finish(false);

    // Runs the decision once, whether it came from the card or the buttons.
    void Finish(bool approved)
    {
        var decide = pending;
        HideApproval();
        decide?.Invoke(approved);
    }

    void HideApproval()
    {
        pending = null;

        approvalHost.Content = null;
        approvalPanel.IsVisible = false;

        approvalTitle.Text = string.Empty;
        approvalDetails.Text = string.Empty;
    }

    void OnSourceClicked(object? sender, SourceClickedEventArgs e)
    {
        if (e.Source is null) popup.IsOpen = true;
        else ((TravelPlannerViewModel)BindingContext).Status = e.Source.Url;
    }

    void OnSourcesClosed(object? sender, EventArgs e) => popup.IsOpen = false;
}
