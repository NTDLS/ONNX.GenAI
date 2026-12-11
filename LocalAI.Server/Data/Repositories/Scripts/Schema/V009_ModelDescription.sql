-- A short note on what each model is for, written from its model card.
ALTER TABLE ModelProfile ADD COLUMN Description TEXT NULL;

UPDATE ModelProfile SET Description = 'Microsoft''s 3.8B assistant trained on reasoning-dense data, with a 128K-token context window. Suited to long documents, reasoning and code; English-focused. No tool calling.' WHERE Id = 'phi-3-mini-128k-instruct';
UPDATE ModelProfile SET Description = 'Microsoft''s 3.8B general assistant: reasoning-dense training, 128K context, multilingual, with function calling. A good all-round choice for chat and tools.' WHERE Id = 'phi-4-mini-instruct';
UPDATE ModelProfile SET Description = 'Phi-4-mini fine-tuned for step-by-step mathematical reasoning. Always thinks before it answers; use it for maths and logic problems, not general chat.' WHERE Id = 'phi-4-mini-reasoning';
UPDATE ModelProfile SET Description = 'Alibaba''s smallest Qwen2.5 assistant (0.5B). Very fast for simple chat, short answers and JSON output; limited knowledge and reasoning. 29+ languages.' WHERE Id = 'qwen2.5-0.5b-instruct';
UPDATE ModelProfile SET Description = 'Alibaba''s 1.5B Qwen2.5 assistant. Good instruction following, structured (JSON) output and tool calls for its size; 29+ languages.' WHERE Id = 'qwen2.5-1.5b-instruct';
UPDATE ModelProfile SET Description = 'Alibaba''s smallest Qwen3 (0.6B), with a switchable thinking mode for maths, logic and code. Very fast; reasoning and tool use are basic at this size.' WHERE Id = 'qwen3-0.6b';
UPDATE ModelProfile SET Description = 'Alibaba''s 1.7B Qwen3 with a switchable thinking mode. A good balance of speed and ability for reasoning, coding, tool calls and 100+ languages.' WHERE Id = 'qwen3-1.7b';
UPDATE ModelProfile SET Description = 'Alibaba''s 4B Qwen3 with a switchable thinking mode. Strong reasoning, coding and agent (tool-calling) skills; slower than the smaller models.' WHERE Id = 'qwen3-4b';
UPDATE ModelProfile SET Description = 'The July 2025 update of Qwen3-4B, without thinking: it answers directly. Better instruction following, knowledge, coding and tool use; a strong default assistant.' WHERE Id = 'qwen3-4b-instruct-2507';
UPDATE ModelProfile SET Description = 'Meta''s 1B Llama 3.2 assistant for multilingual dialogue, summarization and retrieval on small devices. Fast; tool calling is basic at this size.' WHERE Id = 'llama-3.2-1b-instruct';
UPDATE ModelProfile SET Description = 'Meta''s 3B Llama 3.2 assistant for multilingual dialogue, summarization, rewriting and agentic retrieval, with built-in tool calling.' WHERE Id = 'llama-3.2-3b-instruct';
UPDATE ModelProfile SET Description = 'Google''s tiny 270M Gemma 3, meant as a base for task-specific fine-tuning (classification, extraction). Very fast but weak as a general assistant.' WHERE Id = 'gemma-3-270m-it';
UPDATE ModelProfile SET Description = 'Google''s 1B text-only Gemma 3 assistant for question answering, summarization and writing. No tool calling.' WHERE Id = 'gemma-3-1b-it';
UPDATE ModelProfile SET Description = 'Hugging Face''s original 135M base model, trained on educational text. Not a chat model: it continues the text you give it. For experiments only.' WHERE Id = 'smollm-135m';
UPDATE ModelProfile SET Description = 'The original SmolLM 1.7B base model (educational web text, synthetic textbooks, Python). Not a chat model: it continues the text you give it.' WHERE Id = 'smollm-1.7b';
UPDATE ModelProfile SET Description = 'The original SmolLM 1.7B chat model: general knowledge, creative writing and basic Python. English only; weak at arithmetic and complex reasoning. 2K context.' WHERE Id = 'smollm-1.7b-instruct';
UPDATE ModelProfile SET Description = 'Hugging Face''s tiny 135M SmolLM2 assistant for on-device use. Very fast; fine for short, simple replies, not for facts or reasoning.' WHERE Id = 'smollm2-135m-instruct';
UPDATE ModelProfile SET Description = 'SmolLM2 360M assistant for on-device use. A step up from 135M for simple chat, rewriting and summarizing; still limited on knowledge.' WHERE Id = 'smollm2-360m-instruct';
UPDATE ModelProfile SET Description = 'The largest SmolLM2 assistant (1.7B). Good at instruction following, rewriting, summarization and maths for its size, with function calling.' WHERE Id = 'smollm2-1.7b-instruct';
UPDATE ModelProfile SET Description = 'Hugging Face''s 3B SmolLM3 with a switchable thinking mode, long context and 6 languages (English, French, Spanish, German, Italian, Portuguese).' WHERE Id = 'smollm3-3b';

PRAGMA user_version = 9;
