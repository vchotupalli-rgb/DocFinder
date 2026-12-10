# DocFinder

Internal document search and Q&A for PDF, DOCX, and XLSX files.
It ingests files from configured folders, indexes them for semantic and keyword search,
and answers questions with citations. Results are filtered by the caller's groups.

## Layout

```
DocFinder/
  src/DocFinder.Core/      Extraction, chunking, embeddings, hybrid search, ingestion, answers
  src/DocFinder.Api/       ASP.NET Core minimal API + background sync worker
  tests/DocFinder.Tests/   xUnit tests (chunking, access control)
```

## Prerequisites

- .NET 8 SDK
- An OpenAI-compatible model endpoint. For a fully local setup, use Ollama:
  ```bash
  ollama pull nomic-embed-text
  ollama pull llama3.1
  ```

## Setup

```bash
cd DocFinder
dotnet new sln -n DocFinder
dotnet sln add src/DocFinder.Core src/DocFinder.Api tests/DocFinder.Tests
dotnet restore
dotnet build
dotnet test
```

Edit `src/DocFinder.Api/appsettings.json`:
- `Sources[].Path` points to the real folders (network shares, synced SharePoint/Drive folders).
- `Sources[].AllowedGroups` lists the groups that may see each folder.
- `Embedding` and `Chat` point to your model endpoint. Set `ApiKey` for hosted services.

## Run (development)

```bash
cd src/DocFinder.Api
set ASPNETCORE_ENVIRONMENT=Development     # Windows (use export on macOS/Linux)
dotnet run
```

Development mode accepts the `X-Dev-Groups` header to simulate a user:

```bash
curl -X POST http://localhost:5000/api/ask \
  -H "Content-Type: application/json" -H "X-Dev-Groups: all-staff" \
  -d '{"question":"How many days of parental leave do we get?"}'
```

Trigger a sync as an admin:

```bash
curl -X POST http://localhost:5000/api/admin/sync -H "X-Dev-Groups: doc-admins"
```

## API

| Method | Path | Purpose |
|---|---|---|
| GET | `/api/health` | Liveness check |
| POST | `/api/search` | `{ "query": "...", "topK": 8 }` returns ranked passages |
| POST | `/api/ask` | `{ "question": "..." }` returns a cited answer or "not found" |
| POST | `/api/feedback` | `{ "question": "...", "helpful": true, "comment": "" }` |
| POST | `/api/admin/sync` | Runs a sync now (admin group only) |

## Design decisions

- **Access control before ranking.** Chunks are filtered by group before scoring, so restricted text never reaches the scorer, the response, or the LLM prompt.
- **Deny by default.** A chunk with no allowed groups is invisible to everyone.
- **Hybrid retrieval.** Vector search handles meaning ("time off for new parents"). BM25 handles exact terms (policy numbers, product codes). Reciprocal Rank Fusion merges them.
- **Grounded answers.** The model must answer only from numbered sources, cite them, or reply `NOT_FOUND`. Source text is treated as data, which limits prompt injection from documents.
- **Delta sync.** A file is re-processed only when its last-write time or access groups change. Deleted files are removed from the index.

## Production checklist

1. **Authentication.** Replace the dev header with SSO (Windows Negotiate, OIDC, or SAML). Ensure claims include one `groups` claim per group. Keep `X-Dev-Groups` disabled outside Development.
2. **Vector store.** The JSON index suits a single department or tens of thousands of chunks. For more, move `ChunkStore` to Qdrant, pgvector, or Azure AI Search, keeping the same access filter as a server-side filter.
3. **Scanned PDFs.** PdfPig reads only text layers. Add OCR (Tesseract via Tesseract.NET, or Azure AI Document Intelligence) for image-only PDFs. The ingestion log flags files with no extractable text.
4. **Version control.** This version indexes every file it finds. To hide superseded policies, add a metadata field (for example, `status: superseded`) and filter on it.
5. **Permissions sync.** `AllowedGroups` comes from folder config. For SharePoint or Drive, read each file's ACL from the source system during sync.
6. **Secrets.** Store API keys in environment variables or a vault, not in `appsettings.json`.
7. **Logging and audit.** Log user, query, and returned chunk IDs. Protect these logs, since they can reveal sensitive questions.
8. **Hosting.** Run behind your reverse proxy with HTTPS, and restrict access to the intranet.

## Limitations of this version

- The index is held in memory and saved to `data/index.json`. Each sync rewrites the whole file, so keep it to departmental scale.
- Embedding and chat calls are sequential per file. The batch size is 64.
- No OCR, no ACL import from SharePoint/Drive, and no automatic superseded-version detection.
