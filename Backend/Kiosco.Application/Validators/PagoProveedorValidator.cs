using FluentValidation;
using Kiosco.Application.DTOs;
using Kiosco.Domain.Entities;

namespace Kiosco.Application.Validators;

public class PagoProveedorCreateValidator : AbstractValidator<PagoProveedorCreateDto>
{
    public PagoProveedorCreateValidator()
    {
        RuleFor(x => x.Monto)
            .GreaterThan(0).WithMessage("El monto del pago debe ser mayor a cero");

        RuleFor(x => x.Referencia)
            .MaximumLength(50).WithMessage("La referencia no puede exceder 50 caracteres");

        RuleFor(x => x.Observaciones)
            .MaximumLength(500).WithMessage("Las observaciones no pueden exceder 500 caracteres");

        // Sólo dos orígenes posibles: Sistema (0) o Histórico (1).
        RuleFor(x => x.Origen)
            .InclusiveBetween(OrigenPago.Sistema, OrigenPago.Historico)
            .WithMessage("El origen del pago debe ser Sistema (0) o Histórico (1)");
    }
}

public class AplicarPagoCreateValidator : AbstractValidator<AplicarPagoCreateDto>
{
    public AplicarPagoCreateValidator()
    {
        RuleFor(x => x.Aplicaciones)
            .NotEmpty().WithMessage("Debe indicar al menos una compra para aplicar el pago");

        RuleForEach(x => x.Aplicaciones).ChildRules(aplicacion =>
        {
            aplicacion.RuleFor(a => a.IngresoMercaderiaId)
                .GreaterThan(0).WithMessage("La compra es requerida");

            aplicacion.RuleFor(a => a.Monto)
                .GreaterThan(0).WithMessage("El monto aplicado debe ser mayor a cero");
        });
    }
}
