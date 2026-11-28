# 🎙️ SwachhBol — Zero-Form Voice Civic Services

**SwachhBol** eliminates complex municipal complaint forms. Citizens tap once and speak naturally in English, Hindi, or Marathi to report civic issues (garbage, potholes, water leaks, streetlights). An **OpenAI** pipeline transcribes and structures the complaint into JSON, and a **.NET 8 Web API** persists the ticket directly into **SQL Server**.

---

## 🏗️ Architecture
- **Frontend:** .NET MAUI (Cross-platform mobile & desktop voice recorder + Wispr Flow support)
- **Backend:** .NET 8 Minimal Web API (`SwachhBol.Api`)
- **AI Pipeline:** OpenAI `whisper-1` (Speech-to-Text) + `gpt-4o-mini` (Structured JSON extraction & translation)
- **Database:** Microsoft SQL Server 2022 (Auto-migrated on container startup)

---

## 🚀 Quick Start (Docker Compose)

1. **Clone the repository**
   ```bash
   git clone https://github.com
   cd SwachhBol
   ```

2. **Configure Environment Variables**
   Copy `.env.example` to `.env` and add your OpenAI API key:
   ```bash
   cp .env.example .env
   ```

3. **Start the Backend & SQL Server (Single Command)**
   ```bash
   docker compose up --build
   ```
   - The **.NET 8 API** starts on `http://localhost:8080`
   - **SQL Server 2022** starts on `localhost:1433` and automatically initializes `SwachhBolDB` and the `CivicTickets` table.

4. **Launch the .NET MAUI Frontend**
   ```bash
   cd SwachhBol.Maui
   dotnet build -t:Run -f net8.0-windows10.0.19041.0 # Or net8.0-android / net8.0-maccatalyst
   ```

---

## 🔑 Environment Variables

| Variable | Required | Default | Description |
| :--- | :---: | :--- | :--- |
| `OPENAI_API_KEY` | **Yes** | — | Your OpenAI API key (`sk-...`) used for Whisper transcription and GPT-4o-mini structured extraction. |
| `SA_PASSWORD` | No | `SwachhBol@2026Strong!` | Password for the SQL Server `sa` user inside the Docker container. |

---

## 🧪 Testing the API via cURL
```bash
curl -X POST http://localhost:8080/api/tickets/voice \
  -H "Content-Type: application/json" \
  -d '{"transcript": "Bavdhan Chowk ke paas kachra gaadi do din se nahi aayi hai"}'
```
