# Conversium Chat Backend (Sample Slice)

A stripped-down, self-contained slice of the **Conversium** backend – a multi-tenant AI chat system for B2B customers.

This project shows how I design and implement a production-style backend that:

- authenticates and tenants users,
- orchestrates LLM calls and prompt workflows,
- uses vector search to retrieve relevant content, and
- triggers downstream workflows such as sales emails.

---

## Overview

This repo contains a small, focused ASP.NET Core Web API that powers an AI assistant for sales / lead workflows.

Each customer (tenant) has:

- their own **metadata** (company name, website, email, model choice, etc.),
- configurable **genesis prompts** and **user intent prompts**,
- associated **sales assets** stored in a vector database.

At runtime the backend:

1. Authenticates the user and resolves their `ClientId`.
2. Fetches / initialises a **chat prompt object** for the `ClientId + SessionID`.
3. Extracts **user intent** using an LLM.
4. Finds a relevant **asset** from Qdrant based on that intent.
5. Calls the LLM again to produce the response, using the updated prompt.
6. Optionally triggers an **email** and persists state to Azure Table Storage.

This is not a full product – it’s a representative vertical slice designed to show architecture, coding style and integration patterns.

---

## Key Features

- **Multi-tenant configuration**
  - Tenant metadata and prompts stored in Azure Table Storage.
  - Per-tenant model selection, prompt templates and contact workflows.

- **LLM orchestration & intent extraction**
  - Uses OpenAI / Azure OpenAI models for:
    - user-intent extraction,
    - final assistant replies.
  - Prompt engineering and templating are encapsulated in dedicated services.

- **RAG / vector search with Qdrant**
  - Embeddings generated via OpenAI embedding API.
  - Vector similarity search in Qdrant to retrieve relevant sales assets.
  - Assets injected into the chat prompt when similarity thresholds are met.

- **Session state & storage**
  - Chat transcripts and prompt state stored per session in Azure Table Storage.
  - Supports rehydration of context across multiple turns.

- **Email trigger workflow**
  - Detects flags in assistant output.
  - Constructs HTML and text email bodies.
  - Publishes messages to Azure Service Bus for downstream processing.

---

## High-level Architecture

Conceptually, the system looks like:

- **API layer**
  - `AuthenticateController` – issues JWT tokens with `ClientId` claim.
  - `ChatController` – main orchestration endpoint for chat requests.

- **Core services**
  - Prompt management & workflows
  - Intent extraction
  - Vector search & embeddings
  - Storage & metadata
  - Email triggering

- **External dependencies**
  - Azure Table Storage
  - Azure Service Bus
  - OpenAI / Azure OpenAI APIs
  - Qdrant vector DB

---

## Tech Stack

- **Language / Framework**
  - C#, .NET / ASP.NET Core Web API

- **Cloud / Storage**
  - Azure Table Storage
  - Azure Service Bus

- **AI / Vector**
  - OpenAI / Azure OpenAI (chat + embeddings)
  - Qdrant (vector search)

- **Other**
  - Newtonsoft.Json / System.Text.Json
  - Markdig (Markdown → HTML)
  - JWT authentication

---

## Code Tour

### Controllers

- **`AuthenticateController`**
  - Validates origin/IP.
  - Looks up tenant metadata.
  - Issues JWTs embedding a `ClientId` claim for multi-tenancy.

- **`ChatController`**
  - Main POST endpoint for chat requests.
  - Sanitises user input and handles `[init]` first-session calls.
  - Loads / initialises chat prompt state.
  - Invokes intent extraction, asset search, LLM response.
  - Triggers email workflow if relevant.
  - Persists updated prompt state to storage and returns a JSON envelope to the client.

### Core Services

- **Prompt & Workflow**
  - `ChatPromptService` – builds, updates and stores the chat prompt object; injects user and assistant messages.
  - `ChatPromptWorkflowService` – applies higher-level workflow rules (e.g. which contact flow to use).

- **Intent & Assets**
  - `IntentExtractionService` – builds intent prompts and parses LLM responses into a clean intent string.
  - `AssetSearchService` – searches for relevant assets for a tenant using the extracted intent.

- **LLM & Embeddings**
  - `ApiService` / `ApiServiceCompletions` – call OpenAI / Azure OpenAI chat/completions endpoints.
  - `OpenAIEmbeddingService` – generates embeddings for search queries and assets.

- **Vector & Storage**
  - `QdrantService` – wraps Qdrant HTTP API for vector similarity search.
  - `AzureTableStorageClientAccountsService` – manages tenant metadata (`ClientAccountsMetaData`).
  - `AzureTableStorageService` – manages session-level prompt state.

- **Email & Support**
  - `EmailTriggerService` – detects email trigger flags and enqueues email jobs.
  - `JsonMessageService` – loads and parses a JSON response template for the frontend.
  - `SanitizationService`, `ErrorMessageService`, `FileService`, `InitializationService` – supporting utilities.

### Models

- `ChatRequest` – DTO for inbound chat requests (`Request`, `SessionID`, `UserToken`).
- `ClientAccountsMetaData` – per-tenant configuration entity stored in Azure Table Storage.
- `AssetSearchResult` – vector search result (text + score + IDs).
- `EmailInfo` – outbound email payload.

### Utilities

- `Constants` – table names, provider IDs, default prompts and descriptions.
- `StringCleaning` – utilities to remove custom markers, normalise markdown, and clean prompts/responses.
- `AzureTableClientWrappers` – simple wrappers for typed `TableClient` dependencies.

---

## Running Locally (Simplified)

> **Note:** This repo is intended as a code sample. Some integrations (OpenAI, Qdrant, Azure) require your own keys/endpoints. Out of the box, the app will start, but calls that depend on those services will fail until you configure them.

1. **Prerequisites**
   - .NET SDK (version 7.0 or later)
   - Optional (only needed if you want full functionality):
     - Azure Storage (Table)
     - Azure Service Bus
     - Qdrant
     - OpenAI and/or Azure OpenAI credentials

2. **Configuration**
   - Copy `appsettings.sample.json` to **`appsettings.json`**.
   - Replace the placeholder values (`YOUR_...`) with your own:
     - OpenAI / Azure OpenAI keys and endpoints
     - Qdrant endpoint, API key, and collection name
     - Azure Table Storage and Service Bus connection strings
   - If you just want the app to start and explore the structure:
     - You can leave fake values in place – the API will run, but endpoints that call external services will return errors.

3. **Run**
   ```bash
   dotnet restore
   dotnet run

