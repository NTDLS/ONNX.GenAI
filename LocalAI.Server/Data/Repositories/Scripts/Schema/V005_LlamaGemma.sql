-- Llama 3.2 (Llama 3 prompt and tool format) and Gemma 3 (Gemma prompt format, no tool calling).
-- These are transformers.js exports, so a genai_config.json is generated for the q4 build on first load.
INSERT INTO ModelProfile (Id, DisplayName, Path, Variant, ChatFormat, ReasoningMode, ToolFormat, ContextLength, DefaultMaxTokens, Temperature, TopP, TopK, RepetitionPenalty, SystemPromptId, CompactionPromptId, SortOrder) VALUES
('llama-3.2-1b-instruct', 'Llama 3.2 1B Instruct', 'C:\AIModels\onnx-community\Llama-3.2-1B-Instruct-ONNX', 'onnx\model_q4.onnx', 'Llama3', 'None', 'Llama3', 8192, 1024, 0.6, 0.9, 40, 1.0,
 (SELECT Id FROM SystemPrompt WHERE Name = 'Default Assistant'), (SELECT Id FROM CompactionPrompt WHERE Name = 'Brief Compaction'), 80),
('llama-3.2-3b-instruct', 'Llama 3.2 3B Instruct', 'C:\AIModels\onnx-community\Llama-3.2-3B-Instruct-ONNX', 'onnx\model_q4.onnx', 'Llama3', 'None', 'Llama3', 8192, 1024, 0.6, 0.9, 40, 1.0,
 (SELECT Id FROM SystemPrompt WHERE Name = 'Default Assistant'), (SELECT Id FROM CompactionPrompt WHERE Name = 'Default Compaction'), 90),
('gemma-3-1b-it', 'Gemma 3 1B Instruct', 'C:\AIModels\onnx-community\gemma-3-1b-it-ONNX', 'onnx\model_q4.onnx', 'Gemma', 'None', 'None', 8192, 1024, 1.0, 0.95, 64, 1.0,
 (SELECT Id FROM SystemPrompt WHERE Name = 'Default Assistant'), (SELECT Id FROM CompactionPrompt WHERE Name = 'Brief Compaction'), 100);

PRAGMA user_version = 5;
