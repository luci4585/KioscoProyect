using FluentValidation;
using Kiosco.Application.DTOs;

namespace Kiosco.Application.Validators;

/// <summary>
/// Validación de ingresos de mercadería — Etapa 8 (RoadMap §11; RF-036, RF-039,
/// RF-076, RF-077).
/// </summary>
public class IngresoMercaderiaCreateValidator : AbstractValidator<IngresoMercaderiaCreateDto>
{
    public IngresoMercaderiaCreateValidator()
    {
        RuleFor(x => x.ProveedorId)
            .GreaterThan(0).WithMessage("El proveedor es requerido (RF-037)");

        RuleFor(x => x.Detalles)
            .NotEmpty().WithMessage("El ingreso debe incluir al menos un producto");

        RuleForEach(x => x.Detalles).ChildRules(detalle =>
        {
            detalle.RuleFor(d => d.ProductoId)
                .GreaterThan(0).WithMessage("El producto es requerido");

            detalle.RuleFor(d => d.Cantidad)
                .GreaterThan(0).WithMessage("La cantidad debe ser mayor a cero");

            detalle.RuleFor(d => d.CostoUnitario)
                .GreaterThan(0).WithMessage("El costo unitario debe ser mayor a cero (RF-039)");
        });
    }
}

/// <summary>
/// Anulación de una compra — Etapa 5. El motivo es opcional (sólo se
/// limita su longitud).
/// </summary>
public class AnularIngresoValidator : AbstractValidator<AnularIngresoDto>
{
    public AnularIngresoValidator()
    {
        RuleFor(x => x.Motivo)
            .MaximumLength(200).WithMessage("El motivo no puede exceder 200 caracteres");
    }
}
