using FluentValidation;
using Kiosco.Application.DTOs;

namespace Kiosco.Application.Validators;

public class ProductoCreateValidator : AbstractValidator<ProductoCreateDto>
{
    public ProductoCreateValidator()
    {
        RuleFor(x => x.Nombre)
            .NotEmpty().WithMessage("El nombre es requerido")
            .MaximumLength(100).WithMessage("El nombre no puede exceder 100 caracteres");

        RuleFor(x => x.Codigo)
            .NotEmpty().WithMessage("El código es requerido")
            .MaximumLength(50).WithMessage("El código no puede exceder 50 caracteres");

        RuleFor(x => x.RubroId)
            .GreaterThan(0).WithMessage("El rubro es requerido");

        RuleFor(x => x.PrecioVenta)
            .GreaterThan(0).WithMessage("El precio de venta debe ser mayor a cero");

        RuleFor(x => x.Costo)
            .GreaterThan(0).WithMessage("El costo debe ser mayor a cero");

        RuleFor(x => x.StockMinimo)
            .GreaterThanOrEqualTo(0).WithMessage("El stock mínimo no puede ser negativo");

        // Precio de compra por proveedor: vacío (null) o mayor a cero.
        // Un 0 no es un precio válido.
        RuleForEach(x => x.ProveedorPrecios).ChildRules(proveedor =>
        {
            proveedor.RuleFor(p => p.ProveedorId)
                .GreaterThan(0).WithMessage("El proveedor asociado es requerido");

            proveedor.RuleFor(p => p.PrecioCompra)
                .Must(p => !p.HasValue || p.Value > 0)
                .WithMessage("El precio de compra debe ser mayor a cero o quedar vacío");
        });
    }
}

public class ProductoUpdateValidator : AbstractValidator<ProductoUpdateDto>
{
    public ProductoUpdateValidator()
    {
        RuleFor(x => x.Nombre)
            .NotEmpty().WithMessage("El nombre es requerido")
            .MaximumLength(100).WithMessage("El nombre no puede exceder 100 caracteres");

        RuleFor(x => x.Codigo)
            .NotEmpty().WithMessage("El código es requerido")
            .MaximumLength(50).WithMessage("El código no puede exceder 50 caracteres");

        RuleFor(x => x.RubroId)
            .GreaterThan(0).WithMessage("El rubro es requerido");

        RuleFor(x => x.PrecioVenta)
            .GreaterThan(0).WithMessage("El precio de venta debe ser mayor a cero");

        RuleFor(x => x.Costo)
            .GreaterThan(0).WithMessage("El costo debe ser mayor a cero");

        RuleFor(x => x.StockMinimo)
            .GreaterThanOrEqualTo(0).WithMessage("El stock mínimo no puede ser negativo");

        // Precio de compra por proveedor: vacío (null) o mayor a cero.
        // Un 0 no es un precio válido.
        RuleForEach(x => x.ProveedorPrecios).ChildRules(proveedor =>
        {
            proveedor.RuleFor(p => p.ProveedorId)
                .GreaterThan(0).WithMessage("El proveedor asociado es requerido");

            proveedor.RuleFor(p => p.PrecioCompra)
                .Must(p => !p.HasValue || p.Value > 0)
                .WithMessage("El precio de compra debe ser mayor a cero o quedar vacío");
        });
    }
}
