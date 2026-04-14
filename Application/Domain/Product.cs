namespace Application.Domain;

public record Product
{
    public int Id { get; init; }
    public required string Name { get; init; }
    public required string Brand { get; init; }
    public required string Category { get; init; }
    
    /// <summary>
    /// Coleção imutável de sellers. Use WithSeller() para adicionar novos sellers.
    /// </summary>
    public IReadOnlyCollection<ProductSeller> Sellers { get; init; } = Array.Empty<ProductSeller>();
    
    /// <summary>
    /// Cria nova instância do Product com seller adicional (operação imutável).
    /// Se o seller já existir (case-insensitive), retorna a mesma instância.
    /// </summary>
    public Product WithSeller(ProductSeller seller)
    {
        if (HasSeller(seller.SellerName))
            return this; // Seller já existe, retorna mesma instância
            
        return this with 
        { 
            Sellers = Sellers.Append(seller).ToList().AsReadOnly()
        };
    }
    
    /// <summary>
    /// Verifica se seller já existe (case-insensitive)
    /// </summary>
    public bool HasSeller(string sellerName) =>
        Sellers.Any(s => s.SellerName.Equals(sellerName, StringComparison.OrdinalIgnoreCase));
}

public record ProductSeller
{
    public required string SellerName { get; init; }
    public required string SellerProductId { get; init; }
}