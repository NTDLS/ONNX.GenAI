UPDATE
	SystemPrompt
SET
	Name = @Name,
	Description = @Description,
	Content = @Content,
	ModifiedUtc = @ModifiedUtc
WHERE
	Id = @Id
