-- The built-in file tools are no longer limited to the workspace folder: it is only where relative paths start.
UPDATE Setting SET Description = 'The folder relative paths of the built-in file tools start from (absolute paths can point anywhere). Empty means App_Data\Workspace.'
WHERE Name = 'ToolWorkspaceRoot';

PRAGMA user_version = 10;
