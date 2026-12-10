using FluentAssertions;
using Kiosco.Application.DTOs;
using Kiosco.Application.Validators;

namespace Kiosco.Tests.UnitTests;

/// <summary>
/// Tests de los validadores de la cuenta corriente de proveedores
/// (RF-076/RF-077 aplicados a pagos y conciliaciones).
/// </summary>
public class PagoProveedorValidatorTests
{
    // ── Registro de pago ────────────────────────────────────────────────────

    [Fact]
    public void PagoValido_EsValido()
    {
        var dto = new PagoProveedorCreateDto { Monto = 1500, Referencia = "TR-1", Observaciones = "Transferencia" };

        new PagoProveedorCreateValidator().Validate(dto).IsValid.Should().BeTrue();
    }

    [Fact]
    public void MontoCero_EsInvalido()
    {
        var dto = new PagoProveedorCreateDto { Monto = 0 };

        var result = new PagoProveedorCreateValidator().Validate(dto);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Monto");
    }

    [Fact]
    public void MontoNegativo_EsInvalido()
    {
        var dto = new PagoProveedorCreateDto { Monto = -10 };

        new PagoProveedorCreateValidator().Validate(dto).IsValid.Should().BeFalse();
    }

    [Fact]
    public void ReferenciaMayorA50_EsInvalida()
    {
        var dto = new PagoProveedorCreateDto { Monto = 10, Referencia = new string('R', 51) };

        var result = new PagoProveedorCreateValidator().Validate(dto);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Referencia");
    }

    [Fact]
    public void OrigenHistorico_EsInvalidoParaPagosNuevos()
    {
        var dto = new PagoProveedorCreateDto { Monto = 100, Origen = 1 };

        var result = new PagoProveedorCreateValidator().Validate(dto);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Origen");
    }

    // ── Conciliación (aplicación) ───────────────────────────────────────────

    [Fact]
    public void AplicacionValida_EsValida()
    {
        var dto = new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = 1, Monto = 100 },
                new() { IngresoMercaderiaId = 2, Monto = 50 }
            }
        };

        new AplicarPagoCreateValidator().Validate(dto).IsValid.Should().BeTrue();
    }

    [Fact]
    public void SinAplicaciones_EsInvalido()
    {
        var dto = new AplicarPagoCreateDto();

        var result = new AplicarPagoCreateValidator().Validate(dto);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Aplicaciones");
    }

    [Fact]
    public void AplicacionConMontoCero_EsInvalida()
    {
        var dto = new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = 1, Monto = 0 }
            }
        };

        var result = new AplicarPagoCreateValidator().Validate(dto);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName.Contains("Monto"));
    }

    [Fact]
    public void AplicacionSinCompra_EsInvalida()
    {
        var dto = new AplicarPagoCreateDto
        {
            Aplicaciones = new List<AplicacionPagoDto>
            {
                new() { IngresoMercaderiaId = 0, Monto = 10 }
            }
        };

        new AplicarPagoCreateValidator().Validate(dto).IsValid.Should().BeFalse();
    }
}
