-- Server-wide settings (per-model settings live in ModelProfile).
CREATE TABLE Setting
(
	Name TEXT PRIMARY KEY COLLATE NOCASE,
	Value TEXT NOT NULL,
	Description TEXT NOT NULL DEFAULT ''
);

INSERT INTO Setting (Name, Value, Description) VALUES
('IntraOpThreads', '8', 'CPU threads used by ONNX Runtime for each model. 0 lets ONNX Runtime decide (one per physical core). On hybrid CPUs (performance + efficiency cores) a value near the number of performance threads is much faster. Applies when a model is next loaded.'),
('MaxLoadedModels', '1', 'How many models may stay loaded in memory at once; the least recently used is unloaded first.'),
('ToolWorkspaceRoot', '', 'The folder the built-in file tools may read and write. Empty means App_Data\Workspace.'),
('ToolMaxReadBytes', '65536', 'The most bytes read_file returns in one call.'),
('ToolMaxResults', '200', 'The most results list_files, find_files and grep return in one call.');

PRAGMA user_version = 4;
