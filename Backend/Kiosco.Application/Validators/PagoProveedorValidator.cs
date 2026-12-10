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

        // Clave de idempotencia opcional pero acotada (índice único en BD).
        RuleFor(x => x.IdempotenciaClave)
            .MaximumLength(64).WithMessage("La clave de idempotencia no puede exceder 64 caracteres");

        // Los pagos nuevos van siempre por el circuito normal (Sistema).
        // El origen Histórico se conserva sólo para operaciones ya registradas.
        RuleFor(x => x.Origen)
            .Equal(OrigenPago.Sistema)
            .WithMessage("Los pagos nuevos se registran con origen Sistema (0)");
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

            aplicacion.RuleFor(a => a.IdempotenciaClave)
                .MaximumLength(64).WithMessage("La clave de idempotencia no puede exceder 64 caracteres");
        });
    }
}

public class RevertirPagoCreateValidator : AbstractValidator<RevertirPagoCreateDto>
{
    public RevertirPagoCreateValidator()
    {
        // Motivo opcional, mismos límites que la anulación de compras.
        RuleFor(x => x.Motivo)
            .MaximumLength(200).WithMessage("El motivo no puede exceder 200 caracteres");
    }
}
