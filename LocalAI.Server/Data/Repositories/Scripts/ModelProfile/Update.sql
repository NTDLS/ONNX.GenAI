UPDATE
	ModelProfile
SET
	DisplayName = @DisplayName,
	Description = @Description,
	Path = @Path,
	Variant = @Variant,
	ChatFormat = @ChatFormat,
	ReasoningMode = @ReasoningMode,
	ToolFormat = @ToolFormat,
	ContextLength = @ContextLength,
	DefaultMaxTokens = @DefaultMaxTokens,
	Temperature = @Temperature,
	TopP = @TopP,
	TopK = @TopK,
	RepetitionPenalty = @RepetitionPenalty,
	SystemPromptId = @SystemPromptId,
	CompactionPromptId = @CompactionPromptId,
	IsEnabled = @IsEnabled,
	SortOrder = @SortOrder
WHERE
	Id = @Id
