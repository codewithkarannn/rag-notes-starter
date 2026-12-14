# Dev Notes RAG Assistant

A full-stack Retrieval-Augmented Generation (RAG) starter application built with **.NET 10**, **Microsoft Semantic Kernel**, **Qdrant**, **PostgreSQL**, and **Angular**. Upload Markdown or plain-text notes (`.md` / `.txt`, up to 512 KB) and query them with grounded source citations, similarity scores, and per-user daily question quotas.

## Tech Stack

- **Backend:** ASP.NET Core Web API (.NET 10), Entity Framework Core, Microsoft Semantic Kernel
- **LLM & Embeddings:** OpenRouter (`openai/gpt-4o-mini` + `openai/text-embedding-3-small`)
- **Vector Database:** Qdrant (`dev_notes` collection, 1536-dim cosine similarity)
- **Relational Database:** PostgreSQL 17 (stores uploaded documents and daily user quotas)
- **Frontend:** Angular (Standalone Components + Signals)
- **Infrastructure:** Docker Compose

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Node.js 20+ & npm](https://nodejs.org/) and Angular CLI (`npm install -g @angular/cli`)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/)
- An [OpenRouter API Key](https://openrouter.ai/)

## Getting Started

### 1. Clone the Repository

    git clone https://github.com/codewithkarannn/rag-notes-starter.git
    cd rag-notes-starter

### 2. Start Qdrant & PostgreSQL via Docker Compose

    docker compose up -d

This starts:
- **Qdrant** on `http://localhost:6333` (Dashboard: `http://localhost:6333/dashboard`) and gRPC on `6334`
- **PostgreSQL** on `127.0.0.1:5433` (`Database=ragnotes`, `Username=raguser`, `Password=ragpassword`)

Verify both containers are running:

    docker ps

### 3. Configure Secrets & Run the .NET 10 Backend

Navigate to the API project and configure your OpenRouter key and PostgreSQL connection string using .NET User Secrets:

    cd RagNotes.Api

    dotnet user-secrets set "OpenRouter:ApiKey" "sk-or-v1-YOUR-OPENROUTER-KEY"
    dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=127.0.0.1;Port=5433;Database=ragnotes;Username=raguser;Password=ragpassword;Timeout=0;Command Timeout=0;Multiplexing=false"

Start the API (EF Core automatically creates the `Documents` and `UserQuotas` tables on startup):

    dotnet run

Check the terminal output for the active local HTTP port (typically `http://localhost:5000` or `http://localhost:5xxx`).

### 4. Start the Angular Frontend

Open a second terminal, navigate to the Angular UI folder, install dependencies, and start the dev server:

    cd rag-notes-ui
    npm install
    ng serve

> **Note:** If your .NET API runs on a port other than `5000`, update `baseUrl` in `src/app/rag.service.ts` to match the port printed by `dotnet run` (and ensure that port/origin is allowed in `Program.cs` CORS settings).

Open `http://localhost:4200` in your browser.

## API Endpoints

| Method | Endpoint | Description |
| :--- | :--- | :--- |
| `POST` | `/api/docs/ingest` | Uploads a `.md` or `.txt` file (max 512 KB), chunks & embeds text into Qdrant, and saves metadata/content in PostgreSQL. |
| `GET` | `/api/docs` | Lists all uploaded documents stored in PostgreSQL. |
| `POST` | `/api/docs/ask` | Embeds the question, retrieves top matching chunks (`>= 0.45` cosine score), generates a grounded answer, and tracks daily quota (15 questions/day, 5 req/min). |
| `GET` | `/api/docs/quota` | Returns the caller's daily question limit, usage count, and remaining quota. |

## Project Structure

    rag-notes-starter/
    ├── compose.yaml          # Qdrant & PostgreSQL local containers
    ├── RagNotes.Api/         # .NET 10 Web API, Semantic Kernel, EF Core, Qdrant client
    └── rag-notes-ui/         # Angular Signals frontend
