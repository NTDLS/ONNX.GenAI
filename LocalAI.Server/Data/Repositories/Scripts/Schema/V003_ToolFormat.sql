-- How a model formats tool (function) calls: None, Hermes (<tool_call> tags, Qwen) or Phi4 (<|tool_call|> tags).
ALTER TABLE ModelProfile ADD COLUMN ToolFormat TEXT NOT NULL DEFAULT 'None';

UPDATE ModelProfile SET ToolFormat = 'Hermes' WHERE Id IN ('qwen2.5-0.5b-instruct', 'qwen2.5-1.5b-instruct', 'qwen3-0.6b', 'qwen3-1.7b');
UPDATE ModelProfile SET ToolFormat = 'Phi4' WHERE Id = 'phi-4-mini-instruct';

INSERT INTO SystemPrompt (Name, Description, Content, CreatedUtc, ModifiedUtc) VALUES
('File Agent', 'For use with the built-in file tools.',
 'You are a helpful assistant that can work with files in a workspace by calling tools. Use list_files, find_files and grep to discover files, read_file to read them and write_file to create or change them. Paths are relative to the workspace root. Call a tool whenever you need information you do not have, then answer the user from the tool results.',
 strftime('%Y-%m-%d %H:%M:%f', 'now'), strftime('%Y-%m-%d %H:%M:%f', 'now'));

PRAGMA user_version = 3;
