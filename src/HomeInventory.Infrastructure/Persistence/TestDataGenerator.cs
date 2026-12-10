using System.Data;
using System.Text.Json;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Common.ValueObjects;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Spaces;
using HomeInventory.Domain.Stock;
using Microsoft.EntityFrameworkCore;

namespace HomeInventory.Infrastructure.Persistence;

public sealed record TestDataOptions(
    int ItemCount,
    int? Seed = 42,
    bool IndexInFts = true);

public sealed record TestDataGenerationResult(
    int SpacesCount,
    int ItemsCount,
    int StockLotsCount,
    TimeSpan Elapsed);

public sealed class TestDataGenerator
{
    private static readonly string[] RoomNames =
    [
        "Cocina", "Living", "Dormitorio Principal", "Dormitorio 2", "Baño",
        "Garaje", "Lavadero", "Despensa", "Taller", "Quincho"
    ];

    private static readonly string[] FurnitureNames =
    [
        "Alacena alta", "Bajo mesada", "Heladera", "Placard grande", "Escritorio",
        "Mesa de luz", "Biblioteca", "Estantería metálica", "Banco de trabajo",
        "Armario de herramientas", "Cajonera", "Mueble despensa"
    ];

    private static readonly string[] ShelfNames =
    [
        "Estante superior", "Estante medio", "Estante inferior", "Cajón 1", "Cajón 2", "Compartimento lateral"
    ];

    private static readonly string[] BoxNames =
    [
        "Caja herramientas", "Caja ferretería", "Caja medicamentos", "Caja cables",
        "Contenedor hermético A", "Contenedor hermético B", "Caja repuestos"
    ];

    private static readonly Dictionary<string, (string[] Names, string[] Brands, UnitOfMeasure Unit, bool HasExpiry)> CatalogSamples = new()
    {
        ["Comida"] = (
            [
                "Arroz largo fino", "Fideos tallarines", "Harina 000", "Azúcar común",
                "Aceite de girasol", "Leche entera", "Salsa de tomate", "Galletitas dulces",
                "Café molido", "Sal fina", "Lentejas secas", "Atún en lata", "Mayonesa",
                "Vinagre de manzana", "Yerba mate", "Té en saquitos", "Mermelada de ciruela",
                "Cacao en polvo", "Avena instantánea", "Arvejas en lata"
            ],
            ["Gallo", "Lucchetti", "Cañuelas", "Ledesma", "Natura", "La Serenísima", "Arcor", "Taragüí", "La Virginia", "Marolio"],
            UnitOfMeasure.Kilogram,
            true
        ),
        ["Herramientas"] = (
            [
                "Destornillador Phillips", "Destornillador plano", "Martillo galponero",
                "Pinza universal", "Llave francesa 10\"", "Cinta métrica 5m", "Sierra de mano",
                "Taladro percutor", "Juego llaves Allen", "Nivel de mano", "Tornillos autoperforantes 1\"",
                "Tarugos 6mm", "Cinta aisladora", "Lijas grano 120", "Pincel 2 pulgadas",
                "Pegamento de contacto", "Cúter metálico", "Linterna LED recargable"
            ],
            ["Stanley", "Black & Decker", "Bahco", "Bremen", "DeWalt", "Bosch", "Total", "Truper"],
            UnitOfMeasure.Unit,
            false
        ),
        ["Ropa"] = (
            [
                "Remera básica algodón", "Jean clásico azul", "Buzo con capucha",
                "Campera impermeable", "Medias de abrigo", "Zapatillas deportivas",
                "Toalla de baño", "Sábanas 2 plazas", "Pantalón de trabajo", "Chomba piqué"
            ],
            ["Levis", "Nike", "Adidas", "Zara", "Topper", "Cano", "Lacoste"],
            UnitOfMeasure.Unit,
            false
        ),
        ["Electrónica"] = (
            [
                "Cable HDMI 2m", "Cargador USB-C 30W", "Auriculares inalámbricos",
                "Pilas recargables AA", "Pilas AAA", "Disco rígido externo 1TB",
                "Pendrive 64GB", "Tester multímetro digital", "Prolongador 5 tomas 3m",
                "Adaptador universal de viaje", "Mouse inalámbrico", "Teclado mecánico"
            ],
            ["Logitech", "Samsung", "Sony", "Anker", "Kingston", "TP-Link", "Xiaomi", "Philips"],
            UnitOfMeasure.Unit,
            false
        ),
        ["Objetos importantes"] = (
            [
                "Notebook 15\"", "Tablet 10\"", "Cámara réflex", "Reloj pulsera",
                "Joya familiar", "Pasaporte y visas", "Título de propiedad", "Póliza de seguro"
            ],
            ["Apple", "Dell", "Canon", "Seiko", "HP", "Lenovo"],
            UnitOfMeasure.Unit,
            false
        ),
        ["Documentos"] = (
            [
                "Facturas de servicios", "Recibos de sueldo", "Historial clínico familiar",
                "Contrato de alquiler", "Manuales y garantías", "Certificados de estudio"
            ],
            ["Oficial", "Banco", "Carpeta A4", "Legajo"],
            UnitOfMeasure.Unit,
            false
        ),
        ["Otros"] = (
            [
                "Jabón líquido ropa", "Detergente lavavajilla", "Lavandina común",
                "Desinfectante pisos", "Esponjas cocina", "Bolsas de consorcio",
                "Paracetamol 500mg", "Ibuprofeno 400mg", "Alcohol en gel", "Gasas estériles"
            ],
            ["Ariel", "Magistral", "Ayudín", "Poett", "Bayer", "Roemmers", "Ibupirac"],
            UnitOfMeasure.Unit,
            true
        )
    };

    public async Task<TestDataGenerationResult> GenerateAsync(
        AppDbContext dbContext,
        TestDataOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dbContext);
        ArgumentNullException.ThrowIfNull(options);

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var random = options.Seed.HasValue ? new Random(options.Seed.Value) : new Random();
        var householdId = dbContext.HouseholdId;
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // 1. Asegurar categorías semilla
        var seeder = new SystemCategorySeeder();
        await seeder.SeedAsync(dbContext, cancellationToken);

        var categories = await dbContext.Categories
            .Where(c => c.HouseholdId == householdId)
            .ToListAsync(cancellationToken);

        // 2. Crear o recuperar árbol de espacios jerárquico
        var availableSpaces = await EnsureSpaceTreeAsync(dbContext, householdId, cancellationToken);

        // Espacios donde se pueden ubicar lotes (Room, Furniture, Shelf, Box según RN-12)
        var storableSpaces = availableSpaces
            .Where(s => s.Type is SpaceType.Room or SpaceType.Furniture or SpaceType.Shelf or SpaceType.Box)
            .ToList();

        if (storableSpaces.Count == 0)
        {
            throw new InvalidOperationException("No hay espacios válidos para almacenar artículos.");
        }

        // 3. Generación en lotes masivos (batching de 500 items)
        const int batchSize = 500;
        var totalItems = options.ItemCount;
        var createdItemsCount = 0;
        var createdLotsCount = 0;

        var categoryList = categories.ToList();

        for (var batchStart = 0; batchStart < totalItems; batchStart += batchSize)
        {
            var currentBatchCount = Math.Min(batchSize, totalItems - batchStart);
            var itemsBatch = new List<Item>(currentBatchCount);
            var lotsBatch = new List<StockLot>(currentBatchCount);
            var ftsEntries = options.IndexInFts ? new List<(Guid ItemId, string Name, string Desc, string Brand, string Tags, string Notes)>(currentBatchCount) : null;

            for (var i = 0; i < currentBatchCount; i++)
            {
                var globalIndex = batchStart + i + 1;
                var category = categoryList[random.Next(categoryList.Count)];
                var sample = CatalogSamples.TryGetValue(category.Name, out var s) ? s : CatalogSamples["Otros"];

                var baseName = sample.Names[random.Next(sample.Names.Length)];
                var brand = sample.Brands[random.Next(sample.Brands.Length)];
                var itemName = $"{baseName} {brand} #{globalIndex}";
                var description = $"Artículo de prueba generado automáticamente en categoría {category.Name}.";
                var unit = sample.Unit;
                var minStock = (decimal)random.Next(1, 10);
                var purchasePrice = (decimal)Math.Round(random.NextDouble() * 100 + 10, 2);
                var barcode = $"{7790000000000L + globalIndex}";

                var space = storableSpaces[random.Next(storableSpaces.Count)];
                var initialQuantity = (decimal)random.Next(1, 20);

                DateOnly? expiryDate = null;
                if (sample.HasExpiry)
                {
                    var expiryDice = random.Next(100);
                    if (expiryDice < 10)
                    {
                        // Vencido hace entre 1 y 60 días
                        expiryDate = today.AddDays(-random.Next(1, 60));
                    }
                    else if (expiryDice < 25)
                    {
                        // Por vencer en los próximos 3 a 14 días
                        expiryDate = today.AddDays(random.Next(3, 15));
                    }
                    else
                    {
                        // Vence dentro de 30 a 730 días
                        expiryDate = today.AddDays(random.Next(30, 730));
                    }
                }

                var itemCreation = Item.Create(
                    householdId,
                    category.Id,
                    itemName,
                    description,
                    unit,
                    minStock,
                    space.Id,
                    initialQuantity,
                    expiryDate,
                    barcode,
                    brand,
                    null);

                var created = itemCreation.Value!;
                itemsBatch.Add(created.Item);
                lotsBatch.Add(created.FirstLot);

                if (options.IndexInFts)
                {
                    ftsEntries!.Add((
                        created.Item.Id,
                        created.Item.Name,
                        $"{created.Item.Description} {category.Name}",
                        brand,
                        string.Join(' ', created.Item.Tags),
                        created.Item.Notes
                    ));
                }
            }

            await dbContext.Items.AddRangeAsync(itemsBatch, cancellationToken);
            await dbContext.StockLots.AddRangeAsync(lotsBatch, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);

            // Indexar lote en FTS5 si está habilitado
            if (options.IndexInFts && ftsEntries is not null && ftsEntries.Count > 0)
            {
                await InsertFtsBatchAsync(dbContext, householdId, ftsEntries, cancellationToken);
            }

            createdItemsCount += itemsBatch.Count;
            createdLotsCount += lotsBatch.Count;

            // Sin esto el seguimiento de EF Core crece con cada lote y la
            // detección de cambios hace cuadrática la carga de 50.000 artículos.
            dbContext.ChangeTracker.Clear();
        }

        stopwatch.Stop();

        return new TestDataGenerationResult(
            storableSpaces.Count,
            createdItemsCount,
            createdLotsCount,
            stopwatch.Elapsed);
    }

    private static async Task<List<Space>> EnsureSpaceTreeAsync(
        AppDbContext dbContext,
        Guid householdId,
        CancellationToken cancellationToken)
    {
        var existingSpaces = await dbContext.Spaces
            .Where(s => s.HouseholdId == householdId)
            .ToListAsync(cancellationToken);

        if (existingSpaces.Count >= 20)
        {
            return existingSpaces;
        }

        // Crear raíz Home
        var home = Space.Create(householdId, SpaceType.Home, "Casa Principal", null, null).Value!;
        home.UpdateLayout(new Position3D(0, 0, 0), new Dimensions(2000, 300, 1500), 0, "#224488", DateTimeOffset.UtcNow);
        dbContext.Spaces.Add(home);
        await dbContext.SaveChangesAsync(cancellationToken);

        var spacesList = new List<Space> { home };

        // Crear Rooms bajo Home
        var roomIndex = 0;
        foreach (var roomName in RoomNames)
        {
            var room = Space.Create(householdId, SpaceType.Room, roomName, SpaceType.Home, home.Id).Value!;
            room.UpdateLayout(new Position3D(roomIndex * 320, 0, 0), new Dimensions(400, 300, 400), 0, "#4466AA", DateTimeOffset.UtcNow);
            dbContext.Spaces.Add(room);
            spacesList.Add(room);
            roomIndex++;
        }
        await dbContext.SaveChangesAsync(cancellationToken);

        // Crear Furniture bajo Rooms
        var rooms = spacesList.Where(s => s.Type == SpaceType.Room).ToList();
        var furnIndex = 0;
        var furnList = new List<Space>();
        foreach (var furnName in FurnitureNames)
        {
            var parentRoom = rooms[furnIndex % rooms.Count];
            var furn = Space.Create(householdId, SpaceType.Furniture, furnName, SpaceType.Room, parentRoom.Id).Value!;
            furn.UpdateLayout(new Position3D(100, 0, 100), new Dimensions(150, 200, 60), 0, "#886644", DateTimeOffset.UtcNow);
            dbContext.Spaces.Add(furn);
            furnList.Add(furn);
            furnIndex++;
        }
        await dbContext.SaveChangesAsync(cancellationToken);
        spacesList.AddRange(furnList);

        // Crear Shelves y Boxes bajo Furniture
        var shelfAndBoxes = new List<Space>();
        var shelfIndex = 0;
        foreach (var shelfName in ShelfNames)
        {
            var parentFurn = furnList[shelfIndex % furnList.Count];
            var shelf = Space.Create(householdId, SpaceType.Shelf, shelfName, SpaceType.Furniture, parentFurn.Id).Value!;
            dbContext.Spaces.Add(shelf);
            shelfAndBoxes.Add(shelf);
            shelfIndex++;
        }

        var boxIndex = 0;
        foreach (var boxName in BoxNames)
        {
            var parentFurn = furnList[boxIndex % furnList.Count];
            var box = Space.Create(householdId, SpaceType.Box, boxName, SpaceType.Furniture, parentFurn.Id).Value!;
            dbContext.Spaces.Add(box);
            shelfAndBoxes.Add(box);
            boxIndex++;
        }
        await dbContext.SaveChangesAsync(cancellationToken);
        spacesList.AddRange(shelfAndBoxes);

        return spacesList;
    }

    private static async Task InsertFtsBatchAsync(
        AppDbContext dbContext,
        Guid householdId,
        List<(Guid ItemId, string Name, string Desc, string Brand, string Tags, string Notes)> entries,
        CancellationToken cancellationToken)
    {
        var searchService = new Fts5SearchService(dbContext);
        await searchService.EnsureCreatedAsync(dbContext, cancellationToken);

        var connection = dbContext.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;

        // Construcción de inserción por bloques con parámetros
        foreach (var entry in entries)
        {
            command.Parameters.Clear();
            command.CommandText = "INSERT INTO items_search(item_id, household_id, name, description, brand, tags, notes, location_path) VALUES ($item_id, $household_id, $name, $desc, $brand, $tags, $notes, $loc);";

            var pId = command.CreateParameter();
            pId.ParameterName = "$item_id";
            pId.Value = entry.ItemId.ToString();
            command.Parameters.Add(pId);

            var pHousehold = command.CreateParameter();
            pHousehold.ParameterName = "$household_id";
            pHousehold.Value = householdId.ToString();
            command.Parameters.Add(pHousehold);

            var pName = command.CreateParameter();
            pName.ParameterName = "$name";
            pName.Value = entry.Name;
            command.Parameters.Add(pName);

            var pDesc = command.CreateParameter();
            pDesc.ParameterName = "$desc";
            pDesc.Value = entry.Desc;
            command.Parameters.Add(pDesc);

            var pBrand = command.CreateParameter();
            pBrand.ParameterName = "$brand";
            pBrand.Value = entry.Brand;
            command.Parameters.Add(pBrand);

            var pTags = command.CreateParameter();
            pTags.ParameterName = "$tags";
            pTags.Value = entry.Tags;
            command.Parameters.Add(pTags);

            var pNotes = command.CreateParameter();
            pNotes.ParameterName = "$notes";
            pNotes.Value = entry.Notes;
            command.Parameters.Add(pNotes);

            var pLoc = command.CreateParameter();
            pLoc.ParameterName = "$loc";
            pLoc.Value = "Casa › Espacio";
            command.Parameters.Add(pLoc);

            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
