-- Prompts used as the system message of a chat.
CREATE TABLE SystemPrompt
(
	Id INTEGER PRIMARY KEY AUTOINCREMENT,
	Name TEXT NOT NULL UNIQUE COLLATE NOCASE,
	Description TEXT NOT NULL DEFAULT '',
	Content TEXT NOT NULL,
	CreatedUtc TEXT NOT NULL,
	ModifiedUtc TEXT NOT NULL
);

-- Prompts used to summarize (compact) older parts of a conversation.
-- InstructionTemplate placeholders: {transcript}, {previous_summary}, {max_words}.
CREATE TABLE CompactionPrompt
(
	Id INTEGER PRIMARY KEY AUTOINCREMENT,
	Name TEXT NOT NULL UNIQUE COLLATE NOCASE,
	Description TEXT NOT NULL DEFAULT '',
	SystemPrompt TEXT NOT NULL,
	InstructionTemplate TEXT NOT NULL,
	CreatedUtc TEXT NOT NULL,
	ModifiedUtc TEXT NOT NULL
);

-- The models served by the API and their default settings.
CREATE TABLE ModelProfile
(
	Id TEXT PRIMARY KEY COLLATE NOCASE,
	DisplayName TEXT NOT NULL,
	Path TEXT NOT NULL,
	Variant TEXT NULL,
	ChatFormat TEXT NOT NULL,
	ReasoningMode TEXT NOT NULL DEFAULT 'None',
	ContextLength INTEGER NOT NULL DEFAULT 8192,
	DefaultMaxTokens INTEGER NOT NULL DEFAULT 1024,
	Temperature REAL NOT NULL DEFAULT 0.7,
	TopP REAL NOT NULL DEFAULT 0.9,
	TopK INTEGER NOT NULL DEFAULT 40,
	RepetitionPenalty REAL NOT NULL DEFAULT 1.0,
	SystemPromptId INTEGER NULL REFERENCES SystemPrompt (Id) ON DELETE SET NULL,
	CompactionPromptId INTEGER NULL REFERENCES CompactionPrompt (Id) ON DELETE SET NULL,
	IsEnabled INTEGER NOT NULL DEFAULT 1,
	SortOrder INTEGER NOT NULL DEFAULT 0
);

PRAGMA user_version = 1;
