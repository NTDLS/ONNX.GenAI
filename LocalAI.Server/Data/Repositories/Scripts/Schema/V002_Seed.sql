INSERT INTO SystemPrompt (Name, Description, Content, CreatedUtc, ModifiedUtc) VALUES
('Default Assistant', 'General purpose, concise assistant.',
 'You are a helpful, accurate and concise assistant. If you are not sure about something, say so instead of guessing.',
 strftime('%Y-%m-%d %H:%M:%f', 'now'), strftime('%Y-%m-%d %H:%M:%f', 'now')),
('Qwen', 'The default system prompt Qwen models were trained with.',
 'You are Qwen, created by Alibaba Cloud. You are a helpful assistant.',
 strftime('%Y-%m-%d %H:%M:%f', 'now'), strftime('%Y-%m-%d %H:%M:%f', 'now')),
('Phi-4 Mini Reasoning', 'The system prompt recommended by Microsoft for Phi-4-mini-reasoning.',
 'Your name is Phi, an AI math expert developed by Microsoft.',
 strftime('%Y-%m-%d %H:%M:%f', 'now'), strftime('%Y-%m-%d %H:%M:%f', 'now')),
('JSON Responder', 'Asks the model to answer only with JSON.',
 'You are a helpful assistant that always replies with a single valid JSON object and nothing else.',
 strftime('%Y-%m-%d %H:%M:%f', 'now'), strftime('%Y-%m-%d %H:%M:%f', 'now'));

INSERT INTO CompactionPrompt (Name, Description, SystemPrompt, InstructionTemplate, CreatedUtc, ModifiedUtc) VALUES
('Default Compaction', 'Faithful bullet-point summary that keeps facts, decisions and instructions.',
 'You summarize chat transcripts so a conversation can continue with less context. You are faithful to the transcript and never invent details.',
 'Summarize the conversation below so that an assistant could continue it seamlessly.
Keep: the user''s goals and constraints, facts, decisions made, open questions and any instructions the user gave the assistant.
Copy every name, number, code, date and identifier exactly as written; never replace them with a description such as "a code was given".
Omit pleasantries and repetition. Write concise bullet points, at most {max_words} words in total. Output only the summary.

{previous_summary}<transcript>
{transcript}
</transcript>',
 strftime('%Y-%m-%d %H:%M:%f', 'now'), strftime('%Y-%m-%d %H:%M:%f', 'now')),
('Brief Compaction', 'A short paragraph summary for small context windows.',
 'You write very short, faithful summaries of conversations.',
 'Summarize this conversation in one short paragraph of at most {max_words} words. Copy every name, number, code and date exactly as written, and keep anything the user asked the assistant to remember. Output only the summary.

{previous_summary}<transcript>
{transcript}
</transcript>',
 strftime('%Y-%m-%d %H:%M:%f', 'now'), strftime('%Y-%m-%d %H:%M:%f', 'now'));

INSERT INTO ModelProfile (Id, DisplayName, Path, Variant, ChatFormat, ReasoningMode, ContextLength, DefaultMaxTokens, Temperature, TopP, TopK, RepetitionPenalty, SystemPromptId, CompactionPromptId, SortOrder) VALUES
('phi-3-mini-128k-instruct', 'Phi-3 Mini 128k Instruct', 'C:\AIModels\microsoft\Phi-3-mini-128k-instruct-onnx', 'cpu_and_mobile\cpu-int4-rtn-block-32-acc-level-4', 'Phi3', 'None', 8192, 1024, 0.7, 0.9, 40, 1.0,
 (SELECT Id FROM SystemPrompt WHERE Name = 'Default Assistant'), (SELECT Id FROM CompactionPrompt WHERE Name = 'Default Compaction'), 10),
('phi-4-mini-instruct', 'Phi-4 Mini Instruct', 'C:\AIModels\microsoft\Phi-4-mini-instruct-onnx', NULL, 'Phi4', 'None', 8192, 1024, 0.7, 0.9, 40, 1.0,
 (SELECT Id FROM SystemPrompt WHERE Name = 'Default Assistant'), (SELECT Id FROM CompactionPrompt WHERE Name = 'Default Compaction'), 20),
('phi-4-mini-reasoning', 'Phi-4 Mini Reasoning', 'C:\AIModels\microsoft\Phi-4-mini-reasoning-onnx', NULL, 'Phi4', 'Always', 8192, 4096, 0.8, 0.95, 50, 1.0,
 (SELECT Id FROM SystemPrompt WHERE Name = 'Phi-4 Mini Reasoning'), (SELECT Id FROM CompactionPrompt WHERE Name = 'Default Compaction'), 30),
('qwen2.5-0.5b-instruct', 'Qwen2.5 0.5B Instruct', 'C:\AIModels\onnx-community\Qwen2.5-0.5B-Instruct', 'onnx\model_q4.onnx', 'ChatML', 'None', 8192, 1024, 0.7, 0.8, 20, 1.05,
 (SELECT Id FROM SystemPrompt WHERE Name = 'Qwen'), (SELECT Id FROM CompactionPrompt WHERE Name = 'Brief Compaction'), 40),
('qwen2.5-1.5b-instruct', 'Qwen2.5 1.5B Instruct', 'C:\AIModels\onnx-community\Qwen2.5-1.5B-Instruct', 'onnx\model_q4.onnx', 'ChatML', 'None', 8192, 1024, 0.7, 0.8, 20, 1.05,
 (SELECT Id FROM SystemPrompt WHERE Name = 'Qwen'), (SELECT Id FROM CompactionPrompt WHERE Name = 'Default Compaction'), 50),
('qwen3-0.6b', 'Qwen3 0.6B', 'C:\AIModels\onnx-community\Qwen3-0.6B-ONNX', NULL, 'ChatML', 'Toggle', 8192, 2048, 0.6, 0.95, 20, 1.0,
 (SELECT Id FROM SystemPrompt WHERE Name = 'Default Assistant'), (SELECT Id FROM CompactionPrompt WHERE Name = 'Brief Compaction'), 60),
('qwen3-1.7b', 'Qwen3 1.7B', 'C:\AIModels\onnx-community\Qwen3-1.7B-ONNX', NULL, 'ChatML', 'Toggle', 8192, 2048, 0.6, 0.95, 20, 1.0,
 (SELECT Id FROM SystemPrompt WHERE Name = 'Default Assistant'), (SELECT Id FROM CompactionPrompt WHERE Name = 'Default Compaction'), 70);

PRAGMA user_version = 2;
