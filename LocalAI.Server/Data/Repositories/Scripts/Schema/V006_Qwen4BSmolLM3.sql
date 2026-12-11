-- Qwen3-4B (ships a CPU int4 build for ONNX Runtime GenAI; reasoning can be toggled), Qwen3-4B-Instruct-2507 (no
-- reasoning) and SmolLM3-3B (switchable reasoning). The last two are transformers.js exports, so a genai_config.json
-- is generated for their q4 build on first load.

-- The system prompts SmolLM3 was trained with (its chat template uses them when there is no system prompt).
INSERT INTO SystemPrompt (Name, Description, Content, CreatedUtc, ModifiedUtc) VALUES
('SmolLM', 'The default system prompt SmolLM3 was trained with.',
 'You are a helpful AI assistant named SmolLM, trained by Hugging Face.',
 strftime('%Y-%m-%d %H:%M:%f', 'now'), strftime('%Y-%m-%d %H:%M:%f', 'now')),
('SmolLM Reasoning', 'The system prompt SmolLM3 was trained with for thinking mode (Thought and Solution sections).',
 'You are a helpful AI assistant named SmolLM, trained by Hugging Face. Your role as an assistant involves thoroughly exploring questions through a systematic thinking process before providing the final precise and accurate solutions. This requires engaging in a comprehensive cycle of analysis, summarizing, exploration, reassessment, reflection, backtracking, and iteration to develop well-considered thinking process. Please structure your response into two main sections: Thought and Solution using the specified format: <think> Thought section </think> Solution section. In the Thought section, detail your reasoning process in steps. Each step should include detailed considerations such as analysing questions, summarizing relevant findings, brainstorming new ideas, verifying the accuracy of the current steps, refining any errors, and revisiting previous steps. In the Solution section, based on various attempts, explorations, and reflections from the Thought section, systematically present the final solution that you deem correct. The Solution section should be logical, accurate, and concise and detail necessary steps needed to reach the conclusion.',
 strftime('%Y-%m-%d %H:%M:%f', 'now'), strftime('%Y-%m-%d %H:%M:%f', 'now'));
INSERT INTO ModelProfile (Id, DisplayName, Path, Variant, ChatFormat, ReasoningMode, ToolFormat, ContextLength, DefaultMaxTokens, Temperature, TopP, TopK, RepetitionPenalty, SystemPromptId, CompactionPromptId, SortOrder) VALUES
('qwen3-4b', 'Qwen3 4B', 'C:\AIModels\onnx-community\Qwen3-4B-ONNX', NULL, 'ChatML', 'Toggle', 'Hermes', 8192, 2048, 0.6, 0.95, 20, 1.0,
 (SELECT Id FROM SystemPrompt WHERE Name = 'Default Assistant'), (SELECT Id FROM CompactionPrompt WHERE Name = 'Default Compaction'), 75),
('qwen3-4b-instruct-2507', 'Qwen3 4B Instruct 2507', 'C:\AIModels\onnx-community\Qwen3-4B-Instruct-2507-ONNX', 'onnx\model_q4.onnx', 'ChatML', 'None', 'Hermes', 8192, 1024, 0.7, 0.8, 20, 1.0,
 (SELECT Id FROM SystemPrompt WHERE Name = 'Default Assistant'), (SELECT Id FROM CompactionPrompt WHERE Name = 'Default Compaction'), 76),
('smollm3-3b', 'SmolLM3 3B', 'C:\AIModels\HuggingFaceTB\SmolLM3-3B-ONNX', 'onnx\model_q4.onnx', 'SmolLM3', 'Toggle', 'SmolLM3', 8192, 2048, 0.6, 0.95, 40, 1.0,
 (SELECT Id FROM SystemPrompt WHERE Name = 'SmolLM'), (SELECT Id FROM CompactionPrompt WHERE Name = 'Default Compaction'), 110);

PRAGMA user_version = 6;
