using Itzyolotl.Domain.Entities;
using Itzyolotl.Infrastructure.Persistence;

namespace Itzyolotl.Integration.Tests.Support;

public sealed record TestMenu(
    Product Crepa,
    Product Capuchino,
    Product Frappe,
    Product Refresco,
    Product Agotado)
{
    public static async Task<TestMenu> SeedAsync(AppDbContext db)
    {
        var categoria = new Category("Prueba", 1);
        db.Categories.Add(categoria);
        await db.SaveChangesAsync();

        var menu = new TestMenu(
            new Product(categoria.Id, "Crepa de cajeta", 65m, PreparationStation.Crepes, 10),
            new Product(categoria.Id, "Capuchino", 45m, PreparationStation.CoffeeAndPaninis, 4),
            new Product(categoria.Id, "Frappe de vainilla", 60m, PreparationStation.Back, 6),
            new Product(categoria.Id, "Coca-Cola (lata)", 30m, PreparationStation.None, 0),
            new Product(categoria.Id, "Producto agotado", 20m, PreparationStation.Back, 5));

        menu.Agotado.SetAvailability(false);

        db.Products.AddRange(menu.Crepa, menu.Capuchino, menu.Frappe, menu.Refresco, menu.Agotado);
        await db.SaveChangesAsync();

        return menu;
    }

    public static OrderLine Line(Product product, int quantity = 1) =>
        new(
            product.Id,
            product.Name,
            product.Price,
            quantity,
            product.Station,
            product.PreparationMinutes);
}