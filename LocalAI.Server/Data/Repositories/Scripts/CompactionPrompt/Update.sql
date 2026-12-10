UPDATE
	CompactionPrompt
SET
	Name = @Name,
	Description = @Description,
	SystemPrompt = @SystemPrompt,
	InstructionTemplate = @InstructionTemplate,
	ModifiedUtc = @ModifiedUtc
WHERE
	Id = @Id
