using FluentAssertions;
using Kiosco.Application.DTOs;
using Kiosco.Application.Validators;

namespace Kiosco.Tests.UnitTests;

/// <summary>
/// Validaciones del catálogo: ningún producto puede crearse ni editarse con
/// precio de venta o costo igual a cero.
/// </summary>
public class ProductoValidatorTests
{
    private static ProductoCreateDto CreateValido() => new()
    {
        Nombre = "Producto",
        Codigo = "VAL-1",
        RubroId = 1,
        PrecioVenta = 100,
        Costo = 60,
        StockMinimo = 1
    };

    private static ProductoUpdateDto UpdateValido() => new()
    {
        Nombre = "Producto",
        Codigo = "VAL-1",
        RubroId = 1,
        PrecioVenta = 100,
        Costo = 60,
        StockMinimo = 1
    };

    [Fact]
    public void PrecioVentaCero_EsInvalido()
    {
        var dto = CreateValido();
        dto.PrecioVenta = 0;

        var result = new ProductoCreateValidator().Validate(dto);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "PrecioVenta");
    }

    [Fact]
    public void CostoCero_EsInvalido()
    {
        var dto = CreateValido();
        dto.Costo = 0;

        var result = new ProductoCreateValidator().Validate(dto);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Costo");
    }

    [Fact]
    public void UpdatePrecioVentaCero_EsInvalido()
    {
        var dto = UpdateValido();
        dto.PrecioVenta = 0;

        var result = new ProductoUpdateValidator().Validate(dto);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "PrecioVenta");
    }

    [Fact]
    public void UpdateCostoCero_EsInvalido()
    {
        var dto = UpdateValido();
        dto.Costo = 0;

        var result = new ProductoUpdateValidator().Validate(dto);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Costo");
    }
}
