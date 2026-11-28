using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Plugin.Maui.Audio;

namespace SwachhBol.Maui;

public partial class MainPage : ContentPage
{
    private readonly IAudioManager _audioManager;
    private IAudioRecorder? _recorder;
    private readonly HttpClient _httpClient;

    // Android Emulator uses 10.0.2.2 to reach host localhost:8080; Windows/Mac uses localhost
    private static string ApiBaseUrl =>
        DeviceInfo.Platform == DevicePlatform.Android
            ? "http://10.0.2.2:8080"
            : "http://localhost:8080";

    public MainPage()
    {
        InitializeComponent();
        _audioManager = AudioManager.Current;
        _httpClient = new HttpClient { BaseAddress = new Uri(ApiBaseUrl) };
        _ = LoadTicketsAsync();
    }

    private async void OnRecordClicked(object sender, EventArgs e)
    {
        if (_recorder == null || !_recorder.IsRecording)
        {
            var status = await Permissions.RequestAsync<Permissions.Microphone>();
            if (status != PermissionStatus.Granted)
            {
                StatusLabel.Text = "Microphone permission is required.";
                return;
            }

            _recorder = _audioManager.CreateRecorder();
            await _recorder.StartAsync();
            RecordButton.Text = "Stop & Submit Issue";
            RecordButton.BackgroundColor = Colors.Crimson;
            StatusLabel.Text = "Listening... Describe the civic issue and location.";
        }
        else
        {
            var audioSource = await _recorder.StopAsync();
            RecordButton.Text = "Tap to Speak Issue";
            RecordButton.BackgroundColor = Color.FromArgb("#2563EB");
            StatusLabel.Text = "Transcribing & saving to SQL Server...";

            await UploadAudioAsync(audioSource.GetAudioStream());
        }
    }

    private async Task UploadAudioAsync(Stream audioStream)
    {
        try
        {
            using var content = new MultipartFormDataContent();
            var streamContent = new StreamContent(audioStream);
            streamContent.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
            content.Add(streamContent, "audio", "complaint.wav");

            using var response = await _httpClient.PostAsync("/api/tickets/audio", content);
            var json = await ReadJsonResponseAsync(response);

            ShowConfirmation(json);
            await LoadTicketsAsync();
        }
        catch (Exception ex)
        {
            StatusLabel.Text = $"Error: {ex.Message}";
        }
    }

    private async void OnWisprCompleted(object sender, EventArgs e)
    {
        string text = WisprEntry.Text?.Trim() ?? "";
        if (string.IsNullOrEmpty(text)) return;

        WisprEntry.Text = "";
        StatusLabel.Text = "Processing Wispr Flow transcript...";

        try
        {
            using var response = await _httpClient.PostAsJsonAsync("/api/tickets/voice", new { transcript = text });
            var json = await ReadJsonResponseAsync(response);

            ShowConfirmation(json);
            await LoadTicketsAsync();
        }
        catch (Exception ex)
        {
            StatusLabel.Text = $"Error: {ex.Message}";
        }
    }

    private static async Task<JsonElement> ReadJsonResponseAsync(HttpResponseMessage response)
    {
        var responseBody = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"API returned {(int)response.StatusCode} ({response.StatusCode}): {responseBody}");
        }

        if (string.IsNullOrWhiteSpace(responseBody))
            throw new InvalidOperationException("The API returned an empty response instead of ticket JSON.");

        using var document = JsonDocument.Parse(responseBody);
        return document.RootElement.Clone();
    }

    private void ShowConfirmation(JsonElement json)
    {
        StatusLabel.Text = "";
        int id = json.GetProperty("ticketId").GetInt32();
        string cat = json.GetProperty("category").GetString() ?? "";
        string loc = json.GetProperty("location").GetString() ?? "";
        string desc = json.GetProperty("description").GetString() ?? "";

        ConfirmationFrame.IsVisible = true;
        ConfirmationLabel.Text = $"✅ Ticket #{id} Saved to SQL Server!\nCategory: {cat} | Location: {loc}\nIssue: {desc}";
    }

    private async Task LoadTicketsAsync()
    {
        try
        {
            var tickets = await _httpClient.GetFromJsonAsync<List<TicketItem>>("/api/tickets");
            TicketsCollection.ItemsSource = tickets;
        }
        catch
        {
            StatusLabel.Text = "Waiting for Docker API on port 8080...";
        }
    }
}

public class TicketItem
{
    public int TicketId { get; set; }
    public string Category { get; set; } = "";
    public string Location { get; set; } = "";
    public string Description { get; set; } = "";
    public string Urgency { get; set; } = "";
}
