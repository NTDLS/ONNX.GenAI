-- Gemma 3 270M, SmolLM2-360M-Instruct and the SmolLM-1.7B base model.
-- SmolLM2-360M uses its int8 build (smaller and more accurate than q4 at that size); the others use q4.
-- SmolLM-1.7B is a base model (no chat training): it continues text rather than following instructions.

INSERT INTO ModelProfile (Id, DisplayName, Path, Variant, ChatFormat, ReasoningMode, ToolFormat, ContextLength, DefaultMaxTokens, Temperature, TopP, TopK, RepetitionPenalty, SystemPromptId, CompactionPromptId, SortOrder) VALUES
('gemma-3-270m-it', 'Gemma 3 270M IT', 'C:\AIModels\onnx-community\gemma-3-270m-it-ONNX', 'onnx\model_q4.onnx', 'Gemma', 'None', 'None', 8192, 512, 1.0, 0.95, 64, 1.0,
 (SELECT Id FROM SystemPrompt WHERE Name = 'Default Assistant'), (SELECT Id FROM CompactionPrompt WHERE Name = 'Brief Compaction'), 95),
('smollm-1.7b', 'SmolLM 1.7B (base)', 'C:\AIModels\HuggingFaceTB\SmolLM-1.7B', 'onnx\model_q4.onnx', 'ChatML', 'None', 'None', 2048, 256, 0.6, 0.9, 40, 1.1,
 NULL, (SELECT Id FROM CompactionPrompt WHERE Name = 'Brief Compaction'), 102),
('smollm2-360m-instruct', 'SmolLM2 360M Instruct', 'C:\AIModels\HuggingFaceTB\SmolLM2-360M-Instruct', 'onnx\model_int8.onnx', 'ChatML', 'None', 'None', 8192, 512, 0.2, 0.9, 40, 1.1,
 (SELECT Id FROM SystemPrompt WHERE Name = 'SmolLM2'), (SELECT Id FROM CompactionPrompt WHERE Name = 'Brief Compaction'), 105);

-- Keep the SmolLM models in size order within each generation.
UPDATE ModelProfile SET SortOrder = 101 WHERE Id = 'smollm-135m';
UPDATE ModelProfile SET SortOrder = 103 WHERE Id = 'smollm-1.7b-instruct';
UPDATE ModelProfile SET SortOrder = 104 WHERE Id = 'smollm2-135m-instruct';
UPDATE ModelProfile SET SortOrder = 106 WHERE Id = 'smollm2-1.7b-instruct';

PRAGMA user_version = 8;
