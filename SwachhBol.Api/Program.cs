using System.Text.Json;
using Microsoft.Data.SqlClient;
using OpenAI.Audio;
using OpenAI.Chat;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

string connString = builder.Configuration.GetConnectionString("DefaultConnection")!;
string openAiKey = builder.Configuration["OpenAI:ApiKey"] ?? "";

// Auto-initialize SQL Server Database & Table on Docker startup
await EnsureDatabaseAsync(connString);

// 1. POST Audio File -> Whisper Speech-to-Text -> GPT Extraction -> SQL Server
app.MapPost("/api/tickets/audio", async (HttpRequest req) =>
{
    if (!req.HasFormContentType)
        return Results.BadRequest(new { error = "Expected multipart/form-data with an 'audio' file." });

    var form = await req.ReadFormAsync();
    var file = form.Files["audio"];
    if (file is null || file.Length == 0)
        return Results.BadRequest(new { error = "Audio file is missing." });

    await using var stream = file.OpenReadStream();
    AudioClient audioClient = new(model: "whisper-1", apiKey: openAiKey);
    AudioTranscription transcription = await audioClient.TranscribeAudioAsync(stream, file.FileName);

    var ticket = await ExtractAndSaveAsync(transcription.Text, openAiKey, connString);
    return Results.Ok(ticket);
}).DisableAntiforgery();

// 2. POST Transcript (Wispr Flow / Text) -> GPT Extraction -> SQL Server
app.MapPost("/api/tickets/voice", async (VoiceRequest request) =>
{
    if (string.IsNullOrWhiteSpace(request.Transcript))
        return Results.BadRequest(new { error = "Transcript cannot be empty." });

    var ticket = await ExtractAndSaveAsync(request.Transcript, openAiKey, connString);
    return Results.Ok(ticket);
});

// 3. GET Recent Tickets from SQL Server
app.MapGet("/api/tickets", async () =>
{
    var list = new List<TicketDto>();
    await using var conn = new SqlConnection(connString);
    await conn.OpenAsync();

    const string sql = """
        SELECT TOP 20 TicketId, Category, Location, Description, Urgency, RawTranscript, Status, CreatedAt
        FROM CivicTickets
        ORDER BY TicketId DESC;
        """;

    await using var cmd = new SqlCommand(sql, conn);
    await using var reader = await cmd.ExecuteReaderAsync();
    while (await reader.ReadAsync())
    {
        list.Add(new TicketDto(
            reader.GetInt32(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetString(4),
            reader.GetString(5),
            reader.GetString(6),
            reader.GetDateTime(7)
        ));
    }
    return Results.Ok(list);
});

app.Run();

static async Task<object> ExtractAndSaveAsync(string transcript, string apiKey, string connString)
{
    ChatClient chatClient = new(model: "gpt-4o-mini", apiKey: apiKey);

    string systemPrompt = """
        You are SwachhBol, an Indian civic sanitation and municipal voice assistant.
        The citizen may speak in English, Hindi, Marathi, or Hinglish. Translate and extract structured JSON in English:
        - "category": one of ["Garbage & Sanitation", "Water Supply", "Roads & Potholes", "Streetlights", "Drainage", "Other"]
        - "location": extracted street, ward, chowk, or landmark (or "Location not specified")
        - "description": concise 1-sentence English summary of the civic issue
        - "urgency": one of ["Low", "Medium", "High"]
        Return ONLY valid JSON.
        """;

    ChatCompletion completion = await chatClient.CompleteChatAsync(
        [
            new SystemChatMessage(systemPrompt),
            new UserChatMessage(transcript)
        ],
        new ChatCompletionOptions { ResponseFormat = ChatResponseFormat.CreateJsonObjectFormat() }
    );

    var completionText = completion.Content.FirstOrDefault()?.Text;
    if (string.IsNullOrWhiteSpace(completionText))
        throw new InvalidOperationException("OpenAI returned an empty ticket extraction response.");

    var extracted = JsonSerializer.Deserialize<ExtractedTicket>(
        completionText,
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
    if (extracted is null)
        throw new InvalidOperationException("OpenAI returned ticket data that could not be deserialized.");

    int newId;
    await using (var conn = new SqlConnection(connString))
    {
        await conn.OpenAsync();
        const string sql = """
            INSERT INTO CivicTickets (Category, Location, Description, Urgency, RawTranscript)
            OUTPUT INSERTED.TicketId
            VALUES (@Category, @Location, @Description, @Urgency, @RawTranscript);
            """;

        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@Category", extracted.Category ?? "Other");
        cmd.Parameters.AddWithValue("@Location", extracted.Location ?? "Location not specified");
        cmd.Parameters.AddWithValue("@Description", extracted.Description ?? transcript);
        cmd.Parameters.AddWithValue("@Urgency", extracted.Urgency ?? "Medium");
        cmd.Parameters.AddWithValue("@RawTranscript", transcript);

        newId = (int)(await cmd.ExecuteScalarAsync())!;
    }

    return new
    {
        ticketId = newId,
        transcript,
        category = extracted.Category,
        location = extracted.Location,
        description = extracted.Description,
        urgency = extracted.Urgency
    };
}

static async Task EnsureDatabaseAsync(string targetConnString)
{
    var builder = new SqlConnectionStringBuilder(targetConnString);
    string dbName = builder.InitialCatalog;
    builder.InitialCatalog = "master";

    for (int i = 0; i < 10; i++)
    {
        try
        {
            await using var masterConn = new SqlConnection(builder.ConnectionString);
            await masterConn.OpenAsync();
            await using var createDbCmd = new SqlCommand(
                $"IF DB_ID('{dbName}') IS NULL CREATE DATABASE [{dbName}];", masterConn);
            await createDbCmd.ExecuteNonQueryAsync();
            break;
        }
        catch
        {
            await Task.Delay(2000);
        }
    }

    await using var dbConn = new SqlConnection(targetConnString);
    await dbConn.OpenAsync();
    const string createTableSql = """
        IF OBJECT_ID('CivicTickets', 'U') IS NULL
        CREATE TABLE CivicTickets (
            TicketId INT IDENTITY(1,1) PRIMARY KEY,
            Category NVARCHAR(80) NOT NULL,
            Location NVARCHAR(255) NOT NULL,
            Description NVARCHAR(MAX) NOT NULL,
            Urgency NVARCHAR(20) NOT NULL,
            RawTranscript NVARCHAR(MAX) NOT NULL,
            Status NVARCHAR(20) DEFAULT 'Open',
            CreatedAt DATETIME2 DEFAULT SYSUTCDATETIME()
        );
        """;
    await using var tableCmd = new SqlCommand(createTableSql, dbConn);
    await tableCmd.ExecuteNonQueryAsync();
}

record VoiceRequest(string Transcript);
record ExtractedTicket(string Category, string Location, string Description, string Urgency);
record TicketDto(int TicketId, string Category, string Location, string Description, string Urgency, string RawTranscript, string Status, DateTime CreatedAt);
