INSERT INTO SystemPrompt (Name, Description, Content, CreatedUtc, ModifiedUtc)
VALUES (@Name, @Description, @Content, @CreatedUtc, @ModifiedUtc)
RETURNING Id;
