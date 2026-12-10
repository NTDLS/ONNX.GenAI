INSERT INTO CompactionPrompt (Name, Description, SystemPrompt, InstructionTemplate, CreatedUtc, ModifiedUtc)
VALUES (@Name, @Description, @SystemPrompt, @InstructionTemplate, @CreatedUtc, @ModifiedUtc)
RETURNING Id;
