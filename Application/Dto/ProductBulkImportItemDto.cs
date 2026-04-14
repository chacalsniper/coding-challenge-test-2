namespace Application.Dto;

public record ProductBulkImportItemDto
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Brand { get; init; }
    public required string Category { get; init; }
    public required string SellerName { get; init; }
}