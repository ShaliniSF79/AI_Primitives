using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows.Input;
using Syncfusion.Maui.AIAssistView;
using SourceInfo = Syncfusion.Maui.AIAssistView.SourceInfo;

namespace AI_Primitive;

public class TravelPlannerViewModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    // The view handles these because the controls need direct method calls.
    public event Action? Reset;
    public event Action<AssistItem>? ActivityChanged;
    public event Action<AssistToolCallPartItem>? ToolCallReady;
    public event Action<AssistToolCallPartItem, Action<bool>>? ApprovalNeeded;
    public event Action<AgentTrace>? TraceChanged;

    public ObservableCollection<ChatMessage> Messages { get; private set; } = new();
    ObservableCollection<AssistConversationItem> conversations = new();
    public ObservableCollection<AssistConversationItem> Conversations
    {
        get => conversations;
        private set => Set(ref conversations, value);
    }
    readonly Dictionary<AssistConversationItem, ObservableCollection<ChatMessage>> history = new();
    public ObservableCollection<SourceInfo> Sources { get; } = new();

    public ObservableCollection<AssistAgent> Agents { get; } = new()
    {
        new AssistAgent { Id = "planner", Name = "Trip Planner", Role = "Builds itineraries", Description = "Builds itineraries" },
        new AssistAgent { Id = "budget", Name = "Budget Guide", Role = "Keeps costs low", Description = "Keeps costs low" }
    };
    public List<ModelInfo> Models { get; } = new()
    {
        new ModelInfo { Id = "fast", DisplayName = "gpt-4o", Provider = "Demo", Consumption = "1x" },
        new ModelInfo { Id = "pro", DisplayName = "gpt-4o-mini", Provider = "Demo", Consumption = "2x" },
        new ModelInfo { Id = "turbo", DisplayName = "gpt-4o-turbo", Provider = "Demo", Consumption = "4x" },
        new ModelInfo { Id = "custom", DisplayName = "gemini-2.0-flash", Provider = "Demo", Consumption = "1x" },
    };
    public ObservableCollection<IPromptSuggestion> Suggestions { get; } = new()
    {
        new PromptSuggestion { Text = "Plan 3 days in Kyoto" },
        new PromptSuggestion { Text = "Plan 3 days in Paris" },
        new PromptSuggestion { Text = "Plan 3 days in Goa" }
    };
    public ObservableCollection<PromptInputCommand> Commands { get; } = new()
    {
        new PromptInputCommand { Name = "budget", Description = "Show estimated cost" }
    };
    public ObservableCollection<PromptTopicItem> Topics { get; } = new()
    {
        new PromptTopicItem { Id = "Kyoto", Text = "Kyoto", Description = "Temples and gardens" },
        new PromptTopicItem { Id = "Goa", Text = "Goa", Description = "Beaches" }
    };

    ModelInfo? model;
    public ModelInfo? SelectedModel { get => model; set => Set(ref model, value); }
    AssistAgent? agent;
    public AssistAgent? SelectedAgent { get => agent; set => Set(ref agent, value); }
    AssistContextUsage? usage;
    public AssistContextUsage? Usage { get => usage; set => Set(ref usage, value); }
    bool busy;
    public bool IsGenerating { get => busy; set => Set(ref busy, value); }
    string status = "Ask me to plan a trip to Kyoto, Paris or Goa.";
    public string Status { get => status; set => Set(ref status, value); }

    public ICommand SendCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand OpenCommand { get; }
    public ICommand NewChatCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand AgentCommand { get; }

    CancellationTokenSource? run;
    AssistConversationItem? current;
    long tokens;

    public TravelPlannerViewModel()
    {
        SelectedModel = Models[0];
        SelectedAgent = Agents[0];
        SendCommand = new Command<SendPromptEventArgs>(async e => await PlanAsync(e.Text));
        StopCommand = new Command(() => { Cancel(); Status = "Stopped."; });
        NewChatCommand = new Command(NewChat);
        OpenCommand = new Command<ConversationItemSelectedEventArgs>(e => Open(e.Item));
        AgentCommand = new Command<AgentItemSelectedEventArgs>(e => SelectedAgent = e.Agent);
        DeleteCommand = new Command<ConversationItemDeletedEventArgs>(e =>
        {
            history.Remove(e.Item);
            Conversations = new ObservableCollection<AssistConversationItem>(
                Conversations.Where(c => c != e.Item));
            if (current == e.Item) NewChat();
        });
    }

    void Cancel()
    {
        run?.Cancel();
        IsGenerating = false;
    }

    void NewChat()
    {
        Cancel();
        current = null;
        tokens = 0;
        Messages = new();
        Changed(nameof(Messages));
        Sources.Clear();
        Usage = null;
        Reset?.Invoke();
    }

    void Open(AssistConversationItem item)
    {
        if (!history.TryGetValue(item, out var saved)) return;
        NewChat();
        current = item;
        Messages = saved;
        Changed(nameof(Messages));
        tokens = saved.Sum(m => m.Text.Length);
        UpdateUsage(0);
        Status = $"Opened {item.Title}";
    }

    void UpdateUsage(int added)
    {
        tokens += added;
        Usage = new AssistContextUsage(current?.Title ?? "new",
            modelDisplayName: SelectedModel?.DisplayName, contextTokens: tokens, contextWindow: 16000);
    }

    async Task PlanAsync(string? prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt)) return;
        Cancel();
        var source = run = new CancellationTokenSource();
        Reset?.Invoke();
        var trip = Destination.All.FirstOrDefault(d => prompt.Contains(d.City, StringComparison.OrdinalIgnoreCase));
        if (current is null)
        {
            current = Conversations.FirstOrDefault(c =>
                string.Equals(c.Title, prompt, StringComparison.OrdinalIgnoreCase));

            if (current is not null)
            {
                // Same prompt as an earlier chat: continue that conversation
                Messages = history[current];
                Changed(nameof(Messages));
            }
            else
            {
                current = new AssistConversationItem { Title = prompt, DateTime = DateTime.Now };
                history[current] = Messages;
                Conversations = new ObservableCollection<AssistConversationItem>(Conversations) { current };
            }
        }
        Messages.Add(new ChatMessage("You", prompt));
        if (prompt.Contains("/budget", StringComparison.OrdinalIgnoreCase))
        {
            var costs = string.Join("\n", (trip is null ? Destination.All : new[] { trip })
                .Select(d => $"{d.City}: {d.Flight}; {d.Hotel}"));
            Messages.Add(new ChatMessage("Planner", "Sample costs\n" + costs));
            UpdateUsage((prompt.Length + costs.Length) * 2);
            return;
        }
        if (trip is null)
        {
            Messages.Add(new ChatMessage("Planner", "This demo knows Kyoto, Paris and Goa. Please name one."));
            return;
        }

        IsGenerating = true;
        var activity = new AssistItem();
        var spans = new List<AgentTraceSpan> { Span("root", AgentTraceSpanKind.Agent, SelectedAgent?.Name ?? "Planner", 0) };
        Publish(spans, AgentTraceStatus.Running);
        try
        {
            await RunTool("search_flights", "Search flights", trip.Flight, activity, spans, source.Token);
            await RunTool("search_hotels", "Search hotels", trip.Hotel, activity, spans, source.Token);
        }
        catch (OperationCanceledException) { return; }

        var reply = $"{trip.City} (sample data)\n{trip.Plan}\nFlight: {trip.Flight}\nHotel: {trip.Hotel}";
        Messages.Add(new ChatMessage(SelectedAgent?.Name ?? "Planner", reply));
        Sources.Clear();
        Sources.Add(new SourceInfo { Title = $"{trip.City} flight fares", Url = "https://example.com/flights" });
        Sources.Add(new SourceInfo { Title = $"{trip.City} hotel rates", Url = "https://example.com/hotels" });
        UpdateUsage((prompt.Length + reply.Length) * (SelectedModel?.Id == "pro" ? 4 : 2));
        IsGenerating = false;
        Status = "Approve or deny the booking below.";
        AskToBook(trip, activity, spans, source.Token);
    }

    void AskToBook(Destination trip, AssistItem activity, List<AgentTraceSpan> spans, CancellationToken token)
    {
        var call = new AssistToolCallPartItem(toolName: "book_trip", displayName: "Book trip")
        {
            SideEffect = ToolSideEffect.Write,
            ApprovalRisk = ApprovalRisk.High,
            ApprovalReason = $"Reserve {trip.Flight} and {trip.Hotel} (demo only, nothing is booked)",
            Arguments = JsonSerializer.SerializeToElement(new { city = trip.City })
        };
        ApprovalNeeded?.Invoke(call, approved =>
        {
            if (token.IsCancellationRequested) return;
            call.RequiresApproval = false;
            call.State = approved ? ToolCallCardState.Succeeded : ToolCallCardState.Denied;
            call.ResultText = approved ? "Booking confirmed" : "Booking declined";
            activity.Parts.Add(call);
            spans.Add(Span("book", AgentTraceSpanKind.Approval, "Book trip", spans.Count));
            ActivityChanged?.Invoke(activity);
            ToolCallReady?.Invoke(call);
            Publish(spans, AgentTraceStatus.Completed);
            Messages.Add(new ChatMessage("Planner", call.ResultText));
            Status = call.ResultText;
        });
    }

    async Task RunTool(string name, string title, string result, AssistItem activity,
        List<AgentTraceSpan> spans, CancellationToken token)
    {
        Status = $"{title}...";
        await Task.Delay(900, token);
        var call = new AssistToolCallPartItem(toolName: name, displayName: title)
        {
            RequiresApproval = false,
            State = ToolCallCardState.Succeeded,
            ResultText = result,
            DurationText = "0.9 s"
        };
        activity.Parts.Add(call);
        spans.Add(Span(name, AgentTraceSpanKind.Tool, title, spans.Count));
        ActivityChanged?.Invoke(activity);
        ToolCallReady?.Invoke(call);
        Publish(spans, AgentTraceStatus.Running);
    }

    static AgentTraceSpan Span(string id, AgentTraceSpanKind kind, string name, int step) => new()
    {
        Id = id, ParentId = id == "root" ? null : "root", Kind = kind, Name = name,
        Status = AgentTraceStatus.Completed,
        Start = TimeSpan.FromSeconds(step), Duration = TimeSpan.FromSeconds(1)
    };

    void Publish(List<AgentTraceSpan> spans, AgentTraceStatus state) => TraceChanged?.Invoke(new AgentTrace
    {
        RunId = "run", Status = state, Elapsed = TimeSpan.FromSeconds(spans.Count), Spans = spans.ToArray()
    });

    void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        field = value;
        Changed(name);
    }

    void Changed(string? name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
