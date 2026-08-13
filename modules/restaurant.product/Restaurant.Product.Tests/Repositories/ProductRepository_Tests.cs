using Restaurant.Products.Entities;
using Shouldly;
using System;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp.Domain.Repositories;
using Xunit;

namespace Restaurant.Products.Tests.Repositories
{
    public class ProductRepository_Tests : ProductIntegrationTestBase
    {
        private readonly IRepository<Entities.Product, Guid> _productRepository;
        private readonly IRepository<ProductCategory, Guid> _categoryRepository;
        private readonly IRepository<ProductOrganizationUnit, Guid> _productOrganizationUnitRepository;

        public ProductRepository_Tests()
        {
            _productRepository = GetRequiredService<IRepository<Entities.Product, Guid>>();
            _categoryRepository = GetRequiredService<IRepository<ProductCategory, Guid>>();
            _productOrganizationUnitRepository = GetRequiredService<IRepository<ProductOrganizationUnit, Guid>>();
        }

        [Fact]
        public async Task Should_Insert_Product()
        {
            await WithUnitOfWorkAsync(async () =>
            {
                // Arrange
                var category = await CreateTestCategoryAsync();
                var productId = Guid.NewGuid();
                var product = new Product(
                    productId,
                    "Test Pizza",
                    "TST-001",
                    category.Id,
                    25.50m,
                    "pcs",
                    "TRY"
                );

                // Act
                var insertedProduct = await _productRepository.InsertAsync(product, autoSave: true);

                // Assert
                insertedProduct.ShouldNotBeNull();
                insertedProduct.Id.ShouldBe(productId);
                insertedProduct.Name.ShouldBe("Test Pizza");
                insertedProduct.Code.ShouldBe("TST-001");
                insertedProduct.Price.ShouldBe(25.50m);
                insertedProduct.IsActive.ShouldBeTrue();
            });
        }

        [Fact]
        public async Task Should_Get_Product_By_Id()
        {
            await WithUnitOfWorkAsync(async () =>
            {
                // Arrange
                var category = await CreateTestCategoryAsync();
                var product = await CreateTestProductAsync(category.Id);

                // Act
                var retrievedProduct = await _productRepository.GetAsync(product.Id);

                // Assert
                retrievedProduct.ShouldNotBeNull();
                retrievedProduct.Id.ShouldBe(product.Id);
                retrievedProduct.Name.ShouldBe(product.Name);
                retrievedProduct.Code.ShouldBe(product.Code);
            });
        }

        [Fact]
        public async Task Should_Update_Product()
        {
            await WithUnitOfWorkAsync(async () =>
            {
                // Arrange
                var category = await CreateTestCategoryAsync();
                var product = await CreateTestProductAsync(category.Id);
                var newName = "Updated Pizza Name";
                var newPrice = 30.00m;

                // Act
                product.SetName(newName);
                product.SetPrice(newPrice);
                await _productRepository.UpdateAsync(product, autoSave: true);

                // Assert
                var updatedProduct = await _productRepository.GetAsync(product.Id);
                updatedProduct.Name.ShouldBe(newName);
                updatedProduct.Price.ShouldBe(newPrice);
            });
        }

        [Fact]
        public async Task Should_Delete_Product()
        {
            await WithUnitOfWorkAsync(async () =>
            {
                // Arrange
                var category = await CreateTestCategoryAsync();
                var product = await CreateTestProductAsync(category.Id);

                // Act
                await _productRepository.DeleteAsync(product.Id, autoSave: true);

                // Assert
                var exists = await _productRepository.AnyAsync(p => p.Id == product.Id);
                exists.ShouldBeFalse();
            });
        }

        [Fact]
        public async Task Should_Get_List_Of_Products()
        {
            await WithUnitOfWorkAsync(async () =>
            {
                // Arrange
                var category = await CreateTestCategoryAsync();
                await CreateTestProductAsync(category.Id, "Product 1", "PRD-001");
                await CreateTestProductAsync(category.Id, "Product 2", "PRD-002");
                await CreateTestProductAsync(category.Id, "Product 3", "PRD-003");

                // Act
                var products = await _productRepository.GetListAsync();

                // Assert
                products.ShouldNotBeNull();
                products.Count.ShouldBeGreaterThanOrEqualTo(3);
            });
        }

        [Fact]
        public async Task Should_Get_Products_By_Category()
        {
            await WithUnitOfWorkAsync(async () =>
            {
                // Arrange
                var category1 = await CreateTestCategoryAsync("Category 1", "CAT-001");
                var category2 = await CreateTestCategoryAsync("Category 2", "CAT-002");

                await CreateTestProductAsync(category1.Id, "Product 1", "PRD-001");
                await CreateTestProductAsync(category1.Id, "Product 2", "PRD-002");
                await CreateTestProductAsync(category2.Id, "Product 3", "PRD-003");

                // Act
                var category1Products = await _productRepository.GetListAsync(p => p.CategoryId == category1.Id);

                // Assert
                category1Products.Count.ShouldBe(2);
                category1Products.ShouldAllBe(p => p.CategoryId == category1.Id);
            });
        }

        [Fact]
        public async Task Should_Get_Active_Products_Only()
        {
            await WithUnitOfWorkAsync(async () =>
            {
                // Arrange
                var category = await CreateTestCategoryAsync();
                var activeProduct = await CreateTestProductAsync(category.Id, "Active Product", "ACT-001");
                var inactiveProduct = await CreateTestProductAsync(category.Id, "Inactive Product", "INACT-001");

                inactiveProduct.Deactivate();
                await _productRepository.UpdateAsync(inactiveProduct, autoSave: true);

                // Act
                var activeProducts = await _productRepository.GetListAsync(p => p.IsActive);

                // Assert
                activeProducts.ShouldContain(p => p.Id == activeProduct.Id);
                activeProducts.ShouldNotContain(p => p.Id == inactiveProduct.Id);
            });
        }

        [Fact]
        public async Task Should_Find_Product_By_Code()
        {
            await WithUnitOfWorkAsync(async () =>
            {
                // Arrange
                var category = await CreateTestCategoryAsync();
                var product = await CreateTestProductAsync(category.Id, "Test Product", "UNIQUE-001");

                // Act
                var foundProduct = await _productRepository.FirstOrDefaultAsync(p => p.Code == "UNIQUE-001");

                // Assert
                foundProduct.ShouldNotBeNull();
                foundProduct.Id.ShouldBe(product.Id);
                foundProduct.Code.ShouldBe("UNIQUE-001");
            });
        }

        [Fact]
        public async Task Should_Check_Product_Exists()
        {
            await WithUnitOfWorkAsync(async () =>
            {
                // Arrange
                var category = await CreateTestCategoryAsync();
                var product = await CreateTestProductAsync(category.Id);

                // Act
                var exists = await _productRepository.AnyAsync(p => p.Code == product.Code);
                var notExists = await _productRepository.AnyAsync(p => p.Code == "NON-EXISTENT");

                // Assert
                exists.ShouldBeTrue();
                notExists.ShouldBeFalse();
            });
        }

        [Fact]
        public async Task Should_Get_Count_Of_Products()
        {
            await WithUnitOfWorkAsync(async () =>
            {
                // Arrange
                var category = await CreateTestCategoryAsync();
                await CreateTestProductAsync(category.Id, "Product 1", "CNT-001");
                await CreateTestProductAsync(category.Id, "Product 2", "CNT-002");
                await CreateTestProductAsync(category.Id, "Product 3", "CNT-003");

                // Act
                var count = await _productRepository.CountAsync();

                // Assert
                count.ShouldBeGreaterThanOrEqualTo(3);
            });
        }

        [Fact]
        public async Task Should_Get_Products_Available_In_Menu()
        {
            await WithUnitOfWorkAsync(async () =>
            {
                // Arrange
                var category = await CreateTestCategoryAsync();
                var menuProduct = await CreateTestProductAsync(category.Id, "Menu Product", "MENU-001");
                var hiddenProduct = await CreateTestProductAsync(category.Id, "Hidden Product", "HIDDEN-001");

                hiddenProduct.HideFromMenu();
                await _productRepository.UpdateAsync(hiddenProduct, autoSave: true);

                // Act
                var menuProducts = await _productRepository.GetListAsync(p => p.IsAvailableInMenu);

                // Assert
                menuProducts.ShouldContain(p => p.Id == menuProduct.Id);
                menuProducts.ShouldNotContain(p => p.Id == hiddenProduct.Id);
            });
        }

        [Fact]
        public async Task Should_Get_Products_Ordered_By_DisplayOrder()
        {
            await WithUnitOfWorkAsync(async () =>
            {
                // Arrange
                var category = await CreateTestCategoryAsync();
                var product1 = await CreateTestProductAsync(category.Id, "Product 1", "ORD-001");
                var product2 = await CreateTestProductAsync(category.Id, "Product 2", "ORD-002");
                var product3 = await CreateTestProductAsync(category.Id, "Product 3", "ORD-003");

                product1.SetDisplayOrder(3);
                product2.SetDisplayOrder(1);
                product3.SetDisplayOrder(2);

                await _productRepository.UpdateAsync(product1, autoSave: true);
                await _productRepository.UpdateAsync(product2, autoSave: true);
                await _productRepository.UpdateAsync(product3, autoSave: true);

                // Act
                var queryable = await _productRepository.GetQueryableAsync();
                var orderedProducts = queryable
                    .Where(p => p.CategoryId == category.Id)
                    .OrderBy(p => p.DisplayOrder)
                    .ToList();

                // Assert
                orderedProducts[0].Id.ShouldBe(product2.Id);
                orderedProducts[1].Id.ShouldBe(product3.Id);
                orderedProducts[2].Id.ShouldBe(product1.Id);
            });
        }

        /// <summary>
        /// Maliyet artık Product üzerinde değil, şubeye özel ProductOrganizationUnit üzerinde
        /// tutuluyor (bkz. RecipeAppService.UpdateProductCostFromRecipeAsync).
        /// </summary>
        [Fact]
        public async Task Should_Update_Product_Cost_For_OrganizationUnit()
        {
            await WithUnitOfWorkAsync(async () =>
            {
                // Arrange
                var category = await CreateTestCategoryAsync();
                var product = await CreateTestProductAsync(category.Id);
                var organizationUnitId = Guid.NewGuid();
                var link = new ProductOrganizationUnit(Guid.NewGuid(), product.Id, organizationUnitId);
                await _productOrganizationUnitRepository.InsertAsync(link, autoSave: true);
                var newCost = 15.75m;

                // Act
                link.UpdateCost(newCost, "TRY", Guid.NewGuid(), 1);
                await _productOrganizationUnitRepository.UpdateAsync(link, autoSave: true);

                // Assert
                var updatedLink = await _productOrganizationUnitRepository.GetAsync(link.Id);
                updatedLink.Cost.ShouldBe(newCost);
                updatedLink.Currency.ShouldBe("TRY");
            });
        }

        #region Helper Methods

        private async Task<ProductCategory> CreateTestCategoryAsync(string name = "Test Category", string code = "TEST-CAT")
        {
            var category = new ProductCategory(
                Guid.NewGuid(),
                name,
                code
            );
            return await _categoryRepository.InsertAsync(category, autoSave: true);
        }

        private async Task<Product> CreateTestProductAsync(
            Guid categoryId, 
            string name = "Test Product", 
            string code = "TEST-PRD")
        {
            var product = new Product(
                Guid.NewGuid(),
                name,
                code,
                categoryId,
                25.00m,
                "pcs",
                "TRY"
            );
            return await _productRepository.InsertAsync(product, autoSave: true);
        }

        #endregion
    }
}
