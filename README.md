# LocalAI

An OpenAI compatible API (ASP.NET Core, .NET 10) that serves local ONNX models on the **CPU** with
[ONNX Runtime GenAI](https://github.com/microsoft/onnxruntime-genai), plus a test chat page.

| Project | What it is |
| --- | --- |
| `LocalAI.Core` | The model harness, usable without the server: loading models (and generating configs for transformers.js exports), generation, reasoning and tool-call parsing, JSON mode, context compaction and the built-in file tools. It also holds the formats several families share: the `ChatML` prompt format and the `Hermes` tool syntax. |
| `LocalAI.Models.Qwen` | Qwen2.5 and Qwen3 (ChatML prompts, Hermes tool calls). |
| `LocalAI.Models.Phi` | The `Phi3` and `Phi4` prompt formats and the `Phi4` tool syntax. |
| `LocalAI.Models.Llama` | The `Llama3` prompt format and tool syntax. |
| `LocalAI.Models.Gemma` | The `Gemma` prompt format. |
| `LocalAI.Models.SmolLM` | The `SmolLM3` prompt format (switchable reasoning) and tool syntax, and the `SmolLM2` tool syntax (SmolLM and SmolLM2 use ChatML). |
| `LocalAI.Server` | The OpenAI compatible API, the SQLite database and the chat page (`wwwroot`). |
| `LocalAI.Tester` | Console app that tests every model through the API. |

The libraries do not depend on ASP.NET Core or SQLite. Each family library derives from the core's `ChatTemplate` and
`ToolSyntax` classes and exposes an `IModelFamily`; the server adds the families it serves to a `FormatRegistry`, which
finds the formats by the names stored in the database. Supporting another family means adding a library like these
and one line in `Program.cs`.

## Use the libraries in another project

Reference `LocalAI.Core` and the family libraries you need:

```csharp
using LocalAI.Core;
using LocalAI.Core.Chat;
using LocalAI.Core.Formats;

using var model = LocalModel.Load(new ModelDefinition
{
    Id = "qwen3-0.6b",
    Path = @"C:\AIModels\onnx-community\Qwen3-0.6B-ONNX",
    ChatTemplate = ChatMLTemplate.Instance,
    ToolSyntax = HermesToolSyntax.Instance,     //null for models that were not trained to call tools
    ReasoningMode = ReasoningMode.Toggle,
    ContextLength = 8192
});

var reply = model.Chat("What is 12 * 12?");
Console.WriteLine(reply.Content);               //reply.Reasoning holds the thinking

var options = new ChatOptions
{
    Messages = [new ChatMessage("user", "Give me a JSON object with a name and an age.")],
    Thinking = false,
    JsonMode = JsonMode.Object
};
await foreach (var item in model.ChatStreamAsync(options)) { /* CompactionItem, TextItem, DoneItem */ }
```

`ChatOptions` also takes tools (`Tools`, `ToolChoice`; calls come back in `ChatResult.ToolCalls`), stop sequences,
sampling settings and `Compaction` settings. `LocalModelOptions` sets the CPU thread count and where configs for
transformers.js exports are generated (a temp folder by default). For several models with load/unload, use
`ModelLocator`, `LoadedModel` and `ChatRunner` directly, as the server does.

## Run

```powershell
dotnet run --project LocalAI.Server
```

Open <http://localhost:5124> for the chat page. The port is set by `Urls` in `appsettings.json`.

Test all models (the server must be running):

```powershell
dotnet run --project LocalAI.Tester
```

Pass a base URL and a model filter to narrow it down, e.g. `dotnet run --project LocalAI.Tester -- http://localhost:5124 qwen3`.

## Models

All models, their paths and their settings are rows in the `ModelProfile` table, seeded with:

| Id | Folder | Variant used | Reasoning | Tools |
| --- | --- | --- | --- | --- |
| `phi-3-mini-128k-instruct` | `C:\AIModels\microsoft\Phi-3-mini-128k-instruct-onnx` | `cpu_and_mobile\cpu-int4-rtn-block-32-acc-level-4` | – | – |
| `phi-4-mini-instruct` | `C:\AIModels\microsoft\Phi-4-mini-instruct-onnx` | automatic (CPU int4) | – | Phi-4 format |
| `phi-4-mini-reasoning` | `C:\AIModels\microsoft\Phi-4-mini-reasoning-onnx` | automatic (CPU int4) | always | – |
| `qwen2.5-0.5b-instruct` | `C:\AIModels\onnx-community\Qwen2.5-0.5B-Instruct` | `onnx\model_q4.onnx` (generated config) | – | Hermes |
| `qwen2.5-1.5b-instruct` | `C:\AIModels\onnx-community\Qwen2.5-1.5B-Instruct` | `onnx\model_q4.onnx` (generated config) | – | Hermes |
| `qwen3-0.6b` | `C:\AIModels\onnx-community\Qwen3-0.6B-ONNX` | automatic (CPU int4) | toggle | Hermes |
| `qwen3-1.7b` | `C:\AIModels\onnx-community\Qwen3-1.7B-ONNX` | automatic (CPU int4) | toggle | Hermes |
| `qwen3-4b` | `C:\AIModels\onnx-community\Qwen3-4B-ONNX` | automatic (CPU int4) | toggle | Hermes |
| `qwen3-4b-instruct-2507` | `C:\AIModels\onnx-community\Qwen3-4B-Instruct-2507-ONNX` | `onnx\model_q4.onnx` (generated config) | – | Hermes |
| `llama-3.2-1b-instruct` | `C:\AIModels\onnx-community\Llama-3.2-1B-Instruct-ONNX` | `onnx\model_q4.onnx` (generated config) | – | Llama 3 |
| `llama-3.2-3b-instruct` | `C:\AIModels\onnx-community\Llama-3.2-3B-Instruct-ONNX` | `onnx\model_q4.onnx` (generated config) | – | Llama 3 |
| `gemma-3-1b-it` | `C:\AIModels\onnx-community\gemma-3-1b-it-ONNX` | `onnx\model_q4.onnx` (generated config) | – | – |
| `gemma-3-270m-it` | `C:\AIModels\onnx-community\gemma-3-270m-it-ONNX` | `onnx\model_q4.onnx` (generated config) | – | – |
| `smollm-135m` | `C:\AIModels\HuggingFaceTB\SmolLM-135M` | `onnx\model_int8.onnx` (generated config) | – | – |
| `smollm-1.7b` | `C:\AIModels\HuggingFaceTB\SmolLM-1.7B` | `onnx\model_q4.onnx` (generated config) | – | – |
| `smollm-1.7b-instruct` | `C:\AIModels\HuggingFaceTB\SmolLM-1.7B-Instruct` | `onnx\model_q4.onnx` (generated config) | – | – |
| `smollm2-135m-instruct` | `C:\AIModels\HuggingFaceTB\SmolLM2-135M-Instruct` | `onnx\model_int8.onnx` (generated config) | – | – |
| `smollm2-360m-instruct` | `C:\AIModels\HuggingFaceTB\SmolLM2-360M-Instruct` | `onnx\model_int8.onnx` (generated config) | – | – |
| `smollm2-1.7b-instruct` | `C:\AIModels\HuggingFaceTB\SmolLM2-1.7B-Instruct` | `onnx\model_q4.onnx` (generated config) | – | SmolLM2 |
| `smollm3-3b` | `C:\AIModels\HuggingFaceTB\SmolLM3-3B-ONNX` | `onnx\model_q4.onnx` (generated config) | toggle | SmolLM3 |

Only these variants are kept on disk; the GPU, NPU and other precision builds were deleted.

* Folders published for ONNX Runtime GenAI are used as they are; the best CPU build is picked when `Variant` is empty.
* `smollm-135m` and `smollm-1.7b` are base models: they continue text instead of following instructions. The 135M and
  360M models use their int8 build, which at that size is both smaller and more accurate than q4.
* The Qwen2.5, Qwen3-4B-Instruct-2507, Llama 3.2, Gemma 3 and SmolLM folders are transformers.js exports without a `genai_config.json`. One is
  generated from the Hugging Face `config.json` into `App_Data\Prepared\<id>` next to hard links of the model files
  (all of its weight files, e.g. `model_q4.onnx_data` and `model_q4.onnx_data_1`), so the download folders are never changed.
* Prompt formats (from the family libraries; `GET /api/formats` lists them): `ChatML` (Qwen), `Phi3`, `Phi4`, `Llama3` (a system turn with the knowledge cut-off and today's date,
  as in Meta's template) `Gemma` (no system role: the system prompt starts the first user message) and `SmolLM3` (a metadata system block with
`/think` or `/no_think`; its own default prompts are the `SmolLM` and `SmolLM Reasoning` rows in `SystemPrompt`). The BOS token
  these last two need is added only when the tokenizer does not add it itself.
* Each model's prompt format, reasoning mode, tool format, context length, default max tokens, sampling defaults,
  default system prompt and compaction prompt can be edited on the chat page (**Prompts, models & settings… → Models**)
  or with `PUT /api/models/{id}`.

## Database

SQLite at `App_Data\LocalAI.db`, accessed with `NTDLS.SqliteDapperWrapper`. All SQL is in embedded scripts under
`LocalAI.Server\Data\Repositories\Scripts`; schema changes are numbered migration scripts tracked with `PRAGMA user_version`.

| Table | Holds |
| --- | --- |
| `SystemPrompt` | System prompts. |
| `CompactionPrompt` | Prompts for summarizing a conversation (placeholders `{transcript}`, `{previous_summary}`, `{max_words}`). |
| `ModelProfile` | Models, paths and settings. |
| `Setting` | Server-wide settings: `IntraOpThreads`, `MaxLoadedModels`, `ToolMaxReadBytes`, `ToolMaxResults`. |

`IntraOpThreads` defaults to 8: on this Core Ultra 7 155H (6 P-cores + 8 E-cores + 2 LP E-cores) letting
ONNX Runtime use every core was about 3× slower for the 1.7B model (4 vs 12 tokens/s).

## API

### `POST /v1/chat/completions`

Standard OpenAI fields: `model`, `messages` (string or text-part content), `stream`, `stream_options.include_usage`,
`temperature`, `top_p`, `max_tokens` / `max_completion_tokens`, `stop`, `seed`, `response_format`,
`tools`, `tool_choice`, `reasoning_effort`. `n` must be 1.

Extensions: `top_k`, `repetition_penalty`, `enable_thinking` (or `chat_template_kwargs.enable_thinking`),
`system_prompt_id`, `builtin_tools`, `compaction`.

**Reasoning.** Thinking is returned in `message.reasoning_content` (streamed as `delta.reasoning_content`) and never in
`content`. Its token count is in `usage.completion_tokens_details.reasoning_tokens`. Qwen3 can be switched off with
`enable_thinking: false` or `reasoning_effort: "none"`; Phi-4-mini-reasoning always thinks. Reasoning in earlier
assistant messages is not sent back to the model.

**JSON.** `response_format: {"type": "json_object"}` or `{"type": "json_schema", "json_schema": {"schema": …}}`
uses constrained decoding (llguidance), so the output is valid JSON that matches the schema. Models that reason first think
freely, and only the answer after the reasoning is constrained. JSON mode is ignored when tools are offered.

**Tools.** OpenAI-style `tools` / `tool_choice` (`auto`, `required`, `none` or a named function). Calls come back as
`message.tool_calls` with `finish_reason: "tool_calls"`; send results back as `{"role": "tool", "tool_call_id": …}`.
Supported by the Qwen models (Hermes `<tool_call>` format), Phi-4-mini-instruct (`<|tool_call|>` format) and Llama 3.2
(tools in the first user message, calls as bare `{"name", "parameters"}` JSON, results in the `ipython` role); other models
return a 400 when given tools.

**Built-in file tools.** `builtin_tools: true` adds `read_file`, `write_file`, `list_files`, `find_files` and `grep` to the
tools. Relative paths start from the chat's workspace folder (set in the chat page's Tools panel; empty means
`App_Data\Workspace`); absolute paths can point anywhere on the machine, so `write_file` can change any file the server
can write. The client runs them by calling `POST /api/tools/execute` with `{"name": …, "arguments": …, "workspace": …}` (`workspace` is optional); the chat page
does this automatically.

**Context and compaction.** Each model has a context window (`ContextLength`). When a prompt passes
`compaction.threshold` (default 0.75) of the window, the older messages are summarized with the model's compaction prompt
(`compaction.keep_recent`, default 4, are kept word for word), and the summary is added as a system message starting with
`[Summary of the earlier conversation]`. The response includes a `compaction` object (in streams, a chunk with no
choices) whose `messages` should replace the client's history. Send `compaction: {"enabled": false}` to turn it off;
a prompt that does not fit then gets a `context_length_exceeded` error.

### Other endpoints

| Endpoint | Purpose |
| --- | --- |
| `GET /v1/models` | Models with extensions: `context_length`, `reasoning`, `supports_tools`, `available`, `loaded`, `defaults`. |
| `POST /v1/context/compact` | Compact `messages` now; returns the compaction object. |
| `POST /v1/context/tokens` | Count the prompt tokens of `messages`. |
| `GET/POST/PUT/DELETE /api/system-prompts[/{id}]` | System prompts. |
| `GET/POST/PUT/DELETE /api/compaction-prompts[/{id}]` | Compaction prompts. |
| `GET /api/models`, `PUT /api/models/{id}` | Model profiles. |
| `GET /api/formats` | The prompt formats and tool syntaxes the model family libraries provide. |
| `POST /api/models/{id}/load`, `/unload` | Load or unload a model. |
| `GET /api/settings`, `PUT /api/settings/{name}` | Server settings. |
| `GET /api/tools`, `POST /api/tools/execute` | Built-in tool definitions and execution. |

Requests run one at a time (inference is CPU bound). At most `MaxLoadedModels` models stay in memory; the least recently
used one is unloaded first.
