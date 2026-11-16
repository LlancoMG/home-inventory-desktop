using System.Globalization;
using System.Windows;
using System.Windows.Media;
using HomeInventory.Application.Categories;
using HomeInventory.Application.Spaces;
using HomeInventory.Desktop.Presentation;
using HomeInventory.Domain.Catalog;
using HomeInventory.Domain.Items;
using HomeInventory.Domain.Spaces;
using Xunit;

namespace HomeInventory.Desktop.Tests;

public sealed class PresentationTests
{
    [Fact]
    public void PlanLayoutCalculator_ConvertsCentimetersAndKeepsTheProportion()
    {
        var rectangle = PlanLayoutCalculator.Calculate(100, 50, 400, 300, 0.4);

        Assert.Equal(64, rectangle.Left, 3);
        Assert.Equal(44, rectangle.Top, 3);
        Assert.Equal(160, rectangle.Width, 3);
        Assert.Equal(120, rectangle.Height, 3);

        var tiny = PlanLayoutCalculator.Calculate(0, 0, 10, 10, 0.4);

        // Sin mínimos por eje: un espacio pequeño conserva su proporción real.
        Assert.Equal(4, tiny.Width, 3);
        Assert.Equal(4, tiny.Height, 3);
    }

    [Fact]
    public void PlanLayoutCalculator_CalculatesCanvasSize()
    {
        var rectangle = new PlanPixelRect(64, 44, 160, 120);

        var canvas = PlanLayoutCalculator.CalculateCanvasSize([rectangle]);

        Assert.Equal(248, canvas.Width, 3);
        Assert.Equal(188, canvas.Height, 3);

        var empty = PlanLayoutCalculator.CalculateCanvasSize([]);

        Assert.Equal(48, empty.Width, 3);
        Assert.Equal(48, empty.Height, 3);
    }

    [Fact]
    public void PlanLayoutCalculator_CalculatesScaleBarInCentimeters()
    {
        var normal = PlanLayoutCalculator.CalculateScaleBar(0.4);

        Assert.Equal(100, normal.Centimeters, 3);
        Assert.Equal(40, normal.Pixels, 3);

        var zoomed = PlanLayoutCalculator.CalculateScaleBar(1.2);

        Assert.Equal(50, zoomed.Centimeters, 3);
        Assert.Equal(60, zoomed.Pixels, 3);

        var far = PlanLayoutCalculator.CalculateScaleBar(0.1);

        Assert.Equal(500, far.Centimeters, 3);
        Assert.Equal(50, far.Pixels, 3);

        var huge = PlanLayoutCalculator.CalculateScaleBar(200);

        Assert.Equal(10, huge.Centimeters, 3);
        Assert.Equal(2000, huge.Pixels, 3);

        var tiny = PlanLayoutCalculator.CalculateScaleBar(0.001);

        Assert.Equal(2000, tiny.Centimeters, 3);
        Assert.Equal(2, tiny.Pixels, 3);

        Assert.Throws<ArgumentOutOfRangeException>(() => PlanLayoutCalculator.CalculateScaleBar(0));
    }

    [Fact]
    public void PlanLayoutCalculator_CalculatesCursorAnchoredZoomOffsets()
    {
        var (horizontal, vertical) =
            PlanLayoutCalculator.CalculateZoomedOffsets(0, 0, 124, 74, 1.0, 1.15);

        Assert.Equal(15, horizontal, 3);
        Assert.Equal(7.5, vertical, 3);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PlanLayoutCalculator.CalculateZoomedOffsets(0, 0, 0, 0, 0, 1));
    }

    [Fact]
    public void PlanGridBuilder_ChoosesReadableStepsAndBuildsLines()
    {
        var grid = PlanGridBuilder.Build(600, 400, 0.4);

        Assert.Equal(50, grid.StepCentimeters, 3);
        Assert.Equal(20, grid.StepPixels, 3);
        Assert.NotEmpty(grid.MinorLines);
        Assert.NotEmpty(grid.MajorLines);

        var vertical_major = grid.MajorLines
            .Where(line => line.X1 == line.X2)
            .Select(line => line.X1)
            .ToList();
        Assert.Equal(PlanLayoutCalculator.margin, vertical_major[0], 3);
        Assert.Equal(PlanLayoutCalculator.margin + 100, vertical_major[1], 3);
        Assert.Contains(grid.MinorLines, line =>
            line.X1 == line.X2 && Math.Abs(line.X1 - (PlanLayoutCalculator.margin + 20)) < 0.001);
        Assert.All(grid.MajorLines, line =>
            Assert.True(line.X1 == line.X2 || line.Y1 == line.Y2));
        Assert.All(grid.MinorLines, line =>
            Assert.InRange(Math.Max(line.X1, line.Y1), 0, 600));
    }

    [Fact]
    public void PlanGridBuilder_AdaptsToZoomAndRejectsInvalidSizes()
    {
        Assert.Equal(20, PlanGridBuilder.ChooseStepCentimeters(1.2), 3);
        Assert.Equal(200, PlanGridBuilder.ChooseStepCentimeters(0.1), 3);
        Assert.Equal(2000, PlanGridBuilder.ChooseStepCentimeters(0.000001), 3);

        var zoomed = PlanGridBuilder.Build(600, 400, 1.2);

        Assert.Equal(20, zoomed.StepCentimeters, 3);
        Assert.Equal(24, zoomed.StepPixels, 3);

        Assert.Throws<ArgumentOutOfRangeException>(() => PlanGridBuilder.Build(0, 400, 0.4));
        Assert.Throws<ArgumentOutOfRangeException>(() => PlanGridBuilder.Build(600, 0, 0.4));
        Assert.Throws<ArgumentOutOfRangeException>(() => PlanGridBuilder.ChooseStepCentimeters(0));
    }

    [Fact]
    public void PlanSpaceLayoutBuilder_EmptyList_ReturnsEmpty()
    {
        var geometries = PlanSpaceLayoutBuilder.Build([]);

        Assert.Empty(geometries);
    }

    [Theory]
    [InlineData("#aabbcc", "#AABBCC")]
    [InlineData("#AbC", "#AABBCC")]
    [InlineData(" #123456 ", "#123456")]
    public void PlanSpaceColor_NormalizesHexColors(string raw_color, string expected_color)
    {
        Assert.Equal(expected_color, PlanSpaceColor.Normalize(raw_color, SpaceType.Room));
    }

    [Theory]
    [InlineData(null, SpaceType.Room, "#4466AA")]
    [InlineData("", SpaceType.Box, "#995577")]
    [InlineData("azul", SpaceType.Shelf, "#448866")]
    [InlineData("#12", SpaceType.Home, "#224488")]
    [InlineData("#GGGGGG", SpaceType.Furniture, "#886644")]
    public void PlanSpaceColor_FallsBackToTheTypeColor(
        string? raw_color,
        SpaceType type,
        string expected_color)
    {
        Assert.Equal(expected_color, PlanSpaceColor.Normalize(raw_color, type));
    }

    [Theory]
    [InlineData("#FFFFFF", PlanSpaceColor.dark_text)]
    [InlineData("#224488", PlanSpaceColor.light_text)]
    [InlineData("#808080", PlanSpaceColor.light_text)]
    [InlineData("no-es-un-color", PlanSpaceColor.light_text)]
    public void PlanSpaceColor_ChoosesAReadableForeground(string background, string expected_foreground)
    {
        Assert.Equal(expected_foreground, PlanSpaceColor.ForegroundFor(background));
    }

    [Fact]
    public void PlanSpaceLayoutBuilder_NormalizesTheSpaceColor()
    {
        var space = CreateSpace(position_x: 0, position_z: 0, width: 400, depth: 400) with
        {
            Color = "rojo"
        };

        var geometry = Assert.Single(PlanSpaceLayoutBuilder.Build([space]));

        Assert.Equal("#4466AA", geometry.Color);
    }

    [Fact]
    public void PlanSpaceLayoutBuilder_KeepsCentimetersAndShape()
    {
        var space = CreateSpace(position_x: 3, position_z: 1, width: 4, depth: 4) with
        {
            ShapeKind = SpaceShapeKind.Ellipse,
            ShapePoints = ""
        };

        var geometry = Assert.Single(PlanSpaceLayoutBuilder.Build([space]));

        Assert.Equal(3, geometry.PositionX);
        Assert.Equal(1, geometry.PositionZ);
        Assert.Equal(4, geometry.Width);
        Assert.Equal(4, geometry.Depth);
        Assert.Equal(SpaceShapeKind.Ellipse, geometry.ShapeKind);
        Assert.Equal(1, geometry.Version);
    }

    [Fact]
    public void PlanSpaceLayoutBuilder_KeepsNonOverlappingCentimeterPositions()
    {
        var first = CreateSpace(position_x: 0, position_z: 0, width: 100, depth: 100);
        var second = CreateSpace(position_x: 200, position_z: 0, width: 100, depth: 100);

        var geometries = PlanSpaceLayoutBuilder.Build([first, second]);

        Assert.Equal(0m, geometries[0].PositionX);
        Assert.Equal(200m, geometries[1].PositionX);
    }

    [Fact]
    public void PlanSpaceLayoutBuilder_KeepsDuplicatePositions()
    {
        var first = CreateSpace(position_x: 0, position_z: 0, width: 400, depth: 400);
        var second = CreateSpace(position_x: 0, position_z: 0, width: 400, depth: 400);

        var geometries = PlanSpaceLayoutBuilder.Build([first, second]);

        // El plano ya no reordena: las posiciones guardadas se respetan tal cual.
        Assert.Equal(0m, geometries[0].PositionX);
        Assert.Equal(0m, geometries[1].PositionX);
        Assert.Equal(0m, geometries[1].PositionZ);
    }

    [Fact]
    public void PlanSpaceLayoutBuilder_KeepsOverlappingPositions()
    {
        var first = CreateSpace(position_x: 0, position_z: 0, width: 400, depth: 400);
        var second = CreateSpace(position_x: 100, position_z: 0, width: 400, depth: 400);

        var geometries = PlanSpaceLayoutBuilder.Build([first, second]);

        Assert.Equal(0m, geometries[0].PositionX);
        Assert.Equal(100m, geometries[1].PositionX);
    }

    [Fact]
    public void PlanShapeGeometryBuilder_RectangleCoversTheWholeSpace()
    {
        var geometry = PlanShapeGeometryBuilder.Build(SpaceShapeKind.Rectangle, null, 120, 80);

        var rectangle = Assert.IsType<RectangleGeometry>(geometry);
        Assert.Equal(new Rect(0, 0, 120, 80), rectangle.Rect);
        Assert.True(geometry.IsFrozen);
    }

    [Fact]
    public void PlanShapeGeometryBuilder_EllipseFitsTheSpace()
    {
        var geometry = PlanShapeGeometryBuilder.Build(SpaceShapeKind.Ellipse, null, 120, 80);

        var ellipse = Assert.IsType<EllipseGeometry>(geometry);
        Assert.Equal(new Rect(0, 0, 120, 80), ellipse.Bounds);
    }

    [Fact]
    public void PlanShapeGeometryBuilder_PolygonScalesTheNormalizedPoints()
    {
        var geometry = PlanShapeGeometryBuilder.Build(
            SpaceShapeKind.Polygon,
            "0,0;1,0;0.5,1",
            100,
            50);

        var polygon = Assert.IsType<PathGeometry>(geometry);
        Assert.Equal(new Rect(0, 0, 100, 50), polygon.Bounds);
    }

    [Theory]
    [InlineData(0, 80)]
    [InlineData(120, 0)]
    [InlineData(-10, 80)]
    public void PlanShapeGeometryBuilder_WithoutSize_ReturnsEmpty(double width, double height)
    {
        var geometry = PlanShapeGeometryBuilder.Build(SpaceShapeKind.Ellipse, null, width, height);

        Assert.True(geometry.IsEmpty());
    }

    [Fact]
    public void PlanShapeGeometryBuilder_PolygonWithoutEnoughPointsFallsBackToRectangle()
    {
        var geometry = PlanShapeGeometryBuilder.Build(SpaceShapeKind.Polygon, "0,0;1,1", 100, 50);

        var rectangle = Assert.IsType<RectangleGeometry>(geometry);
        Assert.Equal(new Rect(0, 0, 100, 50), rectangle.Rect);
    }

    [Fact]
    public void SpaceOptionsBuilder_BuildsFlattenedOptionsWithDepthPrefixes()
    {
        var home_id = Guid.NewGuid();
        var room_id = Guid.NewGuid();
        var furniture = new SpaceTreeItemDto(
            Guid.NewGuid(), room_id, SpaceType.Furniture, "Alacena", "#886644", 0, []);
        var room = new SpaceTreeItemDto(
            room_id, home_id, SpaceType.Room, "Cocina", "#4466AA", 0, [furniture]);
        var home = new SpaceTreeItemDto(
            home_id, null, SpaceType.Home, "Casa", "#224488", 0, [room]);

        var options = SpaceOptionsBuilder.Build([home]);

        Assert.Equal(3, options.Count);
        Assert.Equal("Casa (Casa)", options[0].DisplayName);
        Assert.Equal("· Cocina (Habitación)", options[1].DisplayName);
        Assert.Equal("·· Alacena (Mueble)", options[2].DisplayName);
        Assert.False(options[0].CanStoreItems);
        Assert.True(options[1].CanStoreItems);
        Assert.True(options[2].CanStoreItems);
    }

    [Fact]
    public void SpaceOptionsBuilder_BuildParentOptions_ExcludesSelfAndDescendants()
    {
        var home_id = Guid.NewGuid();
        var kitchen_id = Guid.NewGuid();
        var pantry_id = Guid.NewGuid();
        var furniture_id = Guid.NewGuid();
        var shelf_id = Guid.NewGuid();

        var shelf = new SpaceTreeItemDto(
            shelf_id, furniture_id, SpaceType.Shelf, "Estante", "#448866", 0, []);
        var furniture = new SpaceTreeItemDto(
            furniture_id, kitchen_id, SpaceType.Furniture, "Alacena", "#886644", 0, [shelf]);
        var kitchen = new SpaceTreeItemDto(
            kitchen_id, home_id, SpaceType.Room, "Cocina", "#4466AA", 0, [furniture]);
        var pantry = new SpaceTreeItemDto(
            pantry_id, home_id, SpaceType.Room, "Despensa", "#4466AA", 1, []);
        var home = new SpaceTreeItemDto(
            home_id, null, SpaceType.Home, "Casa", "#224488", 0, [kitchen, pantry]);

        var furniture_options = SpaceOptionsBuilder.BuildParentOptions([home], furniture_id, SpaceType.Furniture);

        Assert.Equal([kitchen_id, pantry_id], furniture_options.Select(option => option.Id));
        Assert.DoesNotContain(furniture_options, option => option.Id == shelf_id);

        var room_options = SpaceOptionsBuilder.BuildParentOptions([home], kitchen_id, SpaceType.Room);

        Assert.Single(room_options);
        Assert.Equal(home_id, room_options[0].Id);

        Assert.Empty(SpaceOptionsBuilder.BuildParentOptions([home], home_id, SpaceType.Home));
    }

    [Fact]
    public void SpaceOptionsBuilder_ResolvesAllowedChildTypes()
    {
        Assert.Equal(new[] { SpaceType.Home }, SpaceOptionsBuilder.GetAllowedChildTypes(null));
        Assert.Equal(new[] { SpaceType.Room }, SpaceOptionsBuilder.GetAllowedChildTypes(SpaceType.Home));
        Assert.Equal(
            new[] { SpaceType.Furniture, SpaceType.Box },
            SpaceOptionsBuilder.GetAllowedChildTypes(SpaceType.Room));
        Assert.Equal(
            new[] { SpaceType.Shelf, SpaceType.Box },
            SpaceOptionsBuilder.GetAllowedChildTypes(SpaceType.Furniture));
        Assert.Equal(new[] { SpaceType.Box }, SpaceOptionsBuilder.GetAllowedChildTypes(SpaceType.Shelf));
        Assert.Empty(SpaceOptionsBuilder.GetAllowedChildTypes(SpaceType.Box));
    }

    [Fact]
    public void SpaceOptionsBuilder_SuggestsDimensionsPositionsAndColors()
    {
        Assert.Equal((2000m, 300m, 1500m), SpaceOptionsBuilder.SuggestDimensions(SpaceType.Home));
        Assert.Equal((400m, 300m, 400m), SpaceOptionsBuilder.SuggestDimensions(SpaceType.Room));
        Assert.Equal((150m, 200m, 60m), SpaceOptionsBuilder.SuggestDimensions(SpaceType.Furniture));
        Assert.Equal((0m, 0m), SpaceOptionsBuilder.SuggestNextPosition(0));
        Assert.Equal((320m, 0m), SpaceOptionsBuilder.SuggestNextPosition(1));
        Assert.Equal((0m, 320m), SpaceOptionsBuilder.SuggestNextPosition(4));
        Assert.Equal("#224488", SpaceOptionsBuilder.SuggestColor(SpaceType.Home));
        Assert.Equal("#995577", SpaceOptionsBuilder.SuggestColor(SpaceType.Box));
        Assert.True(SpaceOptionsBuilder.IsStorable(SpaceType.Room));
        Assert.False(SpaceOptionsBuilder.IsStorable(SpaceType.Home));
    }

    [Fact]
    public void ItemExtraDataBuilder_NormalizesValuesByFieldType()
    {
        var fields = new[]
        {
            CreateField("material", "Material", CategoryFieldDataType.Text, is_required: true),
            CreateField("estimated_value", "Valor estimado", CategoryFieldDataType.Number),
            CreateField("warranty_until", "Garantía hasta", CategoryFieldDataType.Date),
            CreateField("insured", "Asegurado", CategoryFieldDataType.Boolean),
            CreateField("size", "Talla", CategoryFieldDataType.Choice, options: ["Pequeño", "Grande"])
        };

        var raw_values = new Dictionary<string, string?>
        {
            ["material"] = "  Algodón  ",
            ["estimated_value"] = "12.5",
            ["warranty_until"] = "2026-11-03",
            ["insured"] = "sí",
            ["size"] = "grande"
        };

        var success = ItemExtraDataBuilder.TryBuild(fields, raw_values, out var extra_data, out var error);

        Assert.True(success, error);
        Assert.Equal("Algodón", extra_data["material"]);
        Assert.Equal("12.5", extra_data["estimated_value"]);
        Assert.Equal("2026-11-03", extra_data["warranty_until"]);
        Assert.Equal("true", extra_data["insured"]);
        Assert.Equal("Grande", extra_data["size"]);
    }

    [Fact]
    public void ItemExtraDataBuilder_RequiredFieldMissing_Fails()
    {
        var fields = new[]
        {
            CreateField("material", "Material", CategoryFieldDataType.Text, is_required: true)
        };

        var success = ItemExtraDataBuilder.TryBuild(
            fields,
            new Dictionary<string, string?>(),
            out _,
            out var error);

        Assert.False(success);
        Assert.Contains("Material", error);
        Assert.Contains("obligatorio", error);
    }

    [Theory]
    [InlineData(CategoryFieldDataType.Number, "no-es-un-numero")]
    [InlineData(CategoryFieldDataType.Date, "no-es-una-fecha")]
    [InlineData(CategoryFieldDataType.Boolean, "tal vez")]
    [InlineData(CategoryFieldDataType.Choice, "Mediano")]
    public void ItemExtraDataBuilder_InvalidValue_Fails(CategoryFieldDataType data_type, string raw_value)
    {
        var field = CreateField(
            "value",
            "Valor",
            data_type,
            options: data_type == CategoryFieldDataType.Choice ? ["Pequeño", "Grande"] : []);

        var success = ItemExtraDataBuilder.TryBuild(
            [field],
            new Dictionary<string, string?> { ["value"] = raw_value },
            out _,
            out var error);

        Assert.False(success);
        Assert.Contains("Valor", error);
    }

    [Fact]
    public void ItemExtraDataBuilder_OptionalEmptyValuesAreOmitted()
    {
        var fields = new[]
        {
            CreateField("material", "Material", CategoryFieldDataType.Text),
            CreateField("insured", "Asegurado", CategoryFieldDataType.Boolean)
        };

        var success = ItemExtraDataBuilder.TryBuild(
            fields,
            new Dictionary<string, string?> { ["material"] = " ", ["insured"] = null },
            out var extra_data,
            out var error);

        Assert.True(success, error);
        Assert.Empty(extra_data);
    }

    [Fact]
    public void ItemExtraDataBuilder_RequiredBooleanFalse_IsAccepted()
    {
        var field = CreateField("insured", "Asegurado", CategoryFieldDataType.Boolean, is_required: true);

        var success = ItemExtraDataBuilder.TryBuild(
            [field],
            new Dictionary<string, string?> { ["insured"] = "false" },
            out var extra_data,
            out var error);

        Assert.True(success, error);
        Assert.Equal("false", extra_data["insured"]);
    }

    private static CategoryFieldDto CreateField(
        string key,
        string label,
        CategoryFieldDataType data_type,
        bool is_required = false,
        IReadOnlyList<string>? options = null) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            key,
            label,
            data_type,
            is_required,
            options ?? [],
            0);

    [Fact]
    public void DisplayText_FormatsUnitsSpaceTypesAndExpiry()
    {
        var today = new DateOnly(2026, 10, 28);

        Assert.Equal("unidad", DisplayText.ForUnit(UnitOfMeasure.Unit));
        Assert.Equal("kg", DisplayText.ForUnit(UnitOfMeasure.Kilogram));
        Assert.Equal("Casa", DisplayText.ForSpaceType(SpaceType.Home));
        Assert.Equal("Habitación", DisplayText.ForSpaceType(SpaceType.Room));
        Assert.Equal("Mueble", DisplayText.ForSpaceType(SpaceType.Furniture));
        Assert.Equal("Estante", DisplayText.ForSpaceType(SpaceType.Shelf));
        Assert.Equal("Caja", DisplayText.ForSpaceType(SpaceType.Box));
        Assert.Equal("Sin vencimiento", DisplayText.ForExpiry(null, today));
        Assert.Equal("Vencido hace 1 día(s)", DisplayText.ForExpiry(today.AddDays(-1), today));
        Assert.Equal("Vence hoy", DisplayText.ForExpiry(today, today));
        Assert.Equal("Vence en 5 día(s)", DisplayText.ForExpiry(today.AddDays(5), today));
        Assert.Equal("Vence el 17/11/2026", DisplayText.ForExpiry(today.AddDays(20), today));
        Assert.True(DisplayText.IsExpiringSoon(today.AddDays(14), today));
        Assert.False(DisplayText.IsExpiringSoon(today.AddDays(15), today));
        Assert.False(DisplayText.IsExpiringSoon(null, today));
        Assert.Equal(
            2.5m.ToString("0.##", CultureInfo.CurrentCulture),
            DisplayText.ForQuantity(2.5m));
    }

    [Fact]
    public void PlanItemDragData_RoundTripsItsOwnFormat()
    {
        var item_id = Guid.NewGuid();
        var data = new DataObject(
            PlanItemDragData.Format,
            new PlanItemDragData(item_id, "Arroz"));

        Assert.True(PlanItemDragData.TryGet(data, out var payload));
        Assert.Equal(item_id, payload.ItemId);
        Assert.Equal("Arroz", payload.ItemName);
    }

    [Fact]
    public void PlanItemDragData_RejectsOtherFormatsAndPayloads()
    {
        Assert.False(PlanItemDragData.TryGet(new DataObject(), out _));

        var wrong_payload = new DataObject(PlanItemDragData.Format, "Arroz");
        Assert.False(PlanItemDragData.TryGet(wrong_payload, out _));
    }

    private static SpaceDto CreateSpace(
        decimal position_x,
        decimal position_z,
        decimal width,
        decimal depth) =>
        new(
            Guid.NewGuid(),
            null,
            SpaceType.Room,
            "Habitación",
            string.Empty,
            position_x,
            0,
            position_z,
            width,
            300,
            depth,
            0,
            "#4466AA",
            0,
            1);
}
