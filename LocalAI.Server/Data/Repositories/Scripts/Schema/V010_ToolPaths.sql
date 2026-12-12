-- The workspace folder of the built-in file tools is now chosen per chat (in the chat page), not a server setting.
DELETE FROM Setting WHERE Name = 'ToolWorkspaceRoot';

PRAGMA user_version = 10;
