using Application.Domain;
using FluentAssertions;

namespace Tests.Domain.Entities;

/// <summary>
/// Testes da entidade Product, focando em imutabilidade e comportamento
/// </summary>
public class ProductTests
{
    [Fact]
    public void Product_ShouldBeImmutable_WhenCreated()
    {
        // Arrange & Act
        var product = new Product
        {
            Id = 1,
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics"
        };

        // Assert
        product.Sellers.Should().BeEmpty();
        product.Sellers.Should().BeAssignableTo<IReadOnlyCollection<ProductSeller>>();
    }

    [Fact]
    public void WithSeller_ShouldReturnNewInstance_WhenSellerIsNew()
    {
        // Arrange
        var product = new Product
        {
            Id = 1,
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics"
        };

        var seller = new ProductSeller
        {
            SellerName = "TechStore",
            SellerProductId = "123"
        };

        // Act
        var updatedProduct = product.WithSeller(seller);

        // Assert
        updatedProduct.Should().NotBeSameAs(product, "deve retornar nova instância");
        updatedProduct.Sellers.Should().HaveCount(1);
        updatedProduct.Sellers.Should().Contain(seller);
        product.Sellers.Should().BeEmpty("produto original não deve ser modificado");
    }

    [Fact]
    public void WithSeller_ShouldReturnSameInstance_WhenSellerAlreadyExists()
    {
        // Arrange
        var seller = new ProductSeller
        {
            SellerName = "TechStore",
            SellerProductId = "123"
        };

        var product = new Product
        {
            Id = 1,
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics",
            Sellers = new[] { seller }.ToList().AsReadOnly()
        };

        // Act
        var updatedProduct = product.WithSeller(seller);

        // Assert
        updatedProduct.Should().BeSameAs(product, "não deve criar nova instância quando seller já existe");
        updatedProduct.Sellers.Should().HaveCount(1);
    }

    [Fact]
    public void WithSeller_ShouldBeCaseInsensitive_ForSellerNameComparison()
    {
        // Arrange
        var seller1 = new ProductSeller
        {
            SellerName = "TechStore",
            SellerProductId = "123"
        };

        var product = new Product
        {
            Id = 1,
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics",
            Sellers = new[] { seller1 }.ToList().AsReadOnly()
        };

        var seller2 = new ProductSeller
        {
            SellerName = "TECHSTORE", // Mesma loja, case diferente
            SellerProductId = "456"
        };

        // Act
        var updatedProduct = product.WithSeller(seller2);

        // Assert
        updatedProduct.Should().BeSameAs(product, "deve detectar seller duplicado ignorando case");
        updatedProduct.Sellers.Should().HaveCount(1);
    }

    [Fact]
    public void WithSeller_ShouldAddMultipleSellers_WhenDifferentSellers()
    {
        // Arrange
        var product = new Product
        {
            Id = 1,
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics"
        };

        var seller1 = new ProductSeller { SellerName = "TechStore", SellerProductId = "123" };
        var seller2 = new ProductSeller { SellerName = "MobileShop", SellerProductId = "456" };
        var seller3 = new ProductSeller { SellerName = "ElectroWorld", SellerProductId = "789" };

        // Act
        var product1 = product.WithSeller(seller1);
        var product2 = product1.WithSeller(seller2);
        var product3 = product2.WithSeller(seller3);

        // Assert
        product.Sellers.Should().BeEmpty("original não modificado");
        product1.Sellers.Should().HaveCount(1);
        product2.Sellers.Should().HaveCount(2);
        product3.Sellers.Should().HaveCount(3);
        product3.Sellers.Should().Contain(new[] { seller1, seller2, seller3 });
    }

    [Fact]
    public void HasSeller_ShouldReturnTrue_WhenSellerExists()
    {
        // Arrange
        var seller = new ProductSeller
        {
            SellerName = "TechStore",
            SellerProductId = "123"
        };

        var product = new Product
        {
            Id = 1,
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics",
            Sellers = new[] { seller }.ToList().AsReadOnly()
        };

        // Act & Assert
        product.HasSeller("TechStore").Should().BeTrue();
        product.HasSeller("techstore").Should().BeTrue("deve ser case insensitive");
        product.HasSeller("TECHSTORE").Should().BeTrue("deve ser case insensitive");
    }

    [Fact]
    public void HasSeller_ShouldReturnFalse_WhenSellerDoesNotExist()
    {
        // Arrange
        var product = new Product
        {
            Id = 1,
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics"
        };

        // Act & Assert
        product.HasSeller("TechStore").Should().BeFalse();
    }

    [Fact]
    public void Sellers_ShouldBeReadOnly_CannotModifyDirectly()
    {
        // Arrange
        var product = new Product
        {
            Id = 1,
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics"
        };

        // Act & Assert
        product.Sellers.Should().BeAssignableTo<IReadOnlyCollection<ProductSeller>>();
        
        // Verificar que não tem métodos de mutação
        var sellersType = product.Sellers.GetType();
        sellersType.GetMethod("Add").Should().BeNull("não deve ter método Add");
        sellersType.GetMethod("Remove").Should().BeNull("não deve ter método Remove");
        sellersType.GetMethod("Clear").Should().BeNull("não deve ter método Clear");
    }

    [Fact]
    public void Product_ShouldSupportRecordEquality()
    {
        // Arrange
        var seller = new ProductSeller { SellerName = "TechStore", SellerProductId = "123" };
        var sellers = new[] { seller }.ToList().AsReadOnly(); // Mesma instância de coleção
        
        var product1 = new Product
        {
            Id = 1,
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics",
            Sellers = sellers // Mesma referência
        };

        var product2 = new Product
        {
            Id = 1,
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics",
            Sellers = sellers // Mesma referência
        };

        // Act & Assert
        product1.Should().Be(product2, "records com mesma instância de coleção devem ser iguais");
        (product1 == product2).Should().BeTrue();
    }

    [Fact]
    public void Product_ShouldNotBeEqual_WhenSellersCollectionIsDifferentInstance()
    {
        // Arrange
        var seller = new ProductSeller { SellerName = "TechStore", SellerProductId = "123" };
        
        var product1 = new Product
        {
            Id = 1,
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics",
            Sellers = new[] { seller }.ToList().AsReadOnly() // Instância 1
        };

        var product2 = new Product
        {
            Id = 1,
            Name = "iPhone 15",
            Brand = "Apple",
            Category = "Electronics",
            Sellers = new[] { seller }.ToList().AsReadOnly() // Instância 2 (diferente)
        };

        // Act & Assert
        // Records comparam referência de coleções, não elementos
        product1.Should().NotBe(product2, "diferentes instâncias de coleção tornam records diferentes");
        (product1 == product2).Should().BeFalse();
        
        // Mas os elementos são os mesmos
        product1.Sellers.Should().BeEquivalentTo(product2.Sellers, "elementos são iguais");
    }

    [Fact]
    public void ProductSeller_ShouldBeImmutable()
    {
        // Arrange & Act
        var seller = new ProductSeller
        {
            SellerName = "TechStore",
            SellerProductId = "123"
        };

        // Assert
        seller.SellerName.Should().Be("TechStore");
        seller.SellerProductId.Should().Be("123");
        
        // Verificar que é record
        seller.Should().BeAssignableTo<object>();
        seller.GetType().BaseType?.Name.Should().Be("Object");
    }
}

