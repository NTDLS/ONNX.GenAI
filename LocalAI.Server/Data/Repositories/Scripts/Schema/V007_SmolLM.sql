-- SmolLM (v1) and SmolLM2. All use ChatML; only SmolLM2-1.7B-Instruct was trained to call tools (SmolLM2 syntax).
-- The 135M models use their int8 build, which is smaller and more accurate than q4 at that size.
-- SmolLM-135M is a base model (no chat training): it continues text rather than following instructions.

-- The system prompt SmolLM2's chat template adds when there is none (word for word, without a final period).
INSERT INTO SystemPrompt (Name, Description, Content, CreatedUtc, ModifiedUtc) VALUES
('SmolLM2', 'The default system prompt SmolLM2 was trained with.',
 'You are a helpful AI assistant named SmolLM, trained by Hugging Face',
 strftime('%Y-%m-%d %H:%M:%f', 'now'), strftime('%Y-%m-%d %H:%M:%f', 'now'));

INSERT INTO ModelProfile (Id, DisplayName, Path, Variant, ChatFormat, ReasoningMode, ToolFormat, ContextLength, DefaultMaxTokens, Temperature, TopP, TopK, RepetitionPenalty, SystemPromptId, CompactionPromptId, SortOrder) VALUES
('smollm-135m', 'SmolLM 135M (base)', 'C:\AIModels\HuggingFaceTB\SmolLM-135M', 'onnx\model_int8.onnx', 'ChatML', 'None', 'None', 2048, 256, 0.6, 0.9, 40, 1.1,
 NULL, (SELECT Id FROM CompactionPrompt WHERE Name = 'Brief Compaction'), 104),
('smollm-1.7b-instruct', 'SmolLM 1.7B Instruct', 'C:\AIModels\HuggingFaceTB\SmolLM-1.7B-Instruct', 'onnx\model_q4.onnx', 'ChatML', 'None', 'None', 2048, 512, 0.2, 0.9, 40, 1.05,
 (SELECT Id FROM SystemPrompt WHERE Name = 'Default Assistant'), (SELECT Id FROM CompactionPrompt WHERE Name = 'Brief Compaction'), 105),
('smollm2-135m-instruct', 'SmolLM2 135M Instruct', 'C:\AIModels\HuggingFaceTB\SmolLM2-135M-Instruct', 'onnx\model_int8.onnx', 'ChatML', 'None', 'None', 8192, 512, 0.2, 0.9, 40, 1.1,
 (SELECT Id FROM SystemPrompt WHERE Name = 'SmolLM2'), (SELECT Id FROM CompactionPrompt WHERE Name = 'Brief Compaction'), 106),
('smollm2-1.7b-instruct', 'SmolLM2 1.7B Instruct', 'C:\AIModels\HuggingFaceTB\SmolLM2-1.7B-Instruct', 'onnx\model_q4.onnx', 'ChatML', 'None', 'SmolLM2', 8192, 1024, 0.2, 0.9, 40, 1.05,
 (SELECT Id FROM SystemPrompt WHERE Name = 'SmolLM2'), (SELECT Id FROM CompactionPrompt WHERE Name = 'Default Compaction'), 107);

PRAGMA user_version = 7;
