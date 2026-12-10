using FluentValidation;
using Kiosco.Application.DTOs;

namespace Kiosco.Application.Validators;

public class ProveedorCreateValidator : AbstractValidator<ProveedorCreateDto>
{
    public ProveedorCreateValidator()
    {
        RuleFor(x => x.RazonSocial)
            .NotEmpty().WithMessage("La razón social es requerida")
            .MaximumLength(150).WithMessage("La razón social no puede exceder 150 caracteres");

        // CUIT opcional: si se informa, 11 dígitos (se ignoran guiones/espacios
        // al tipear; la normalización a sólo dígitos la hace el servicio).
        RuleFor(x => x.Cuit)
            .Must(cuit => string.IsNullOrWhiteSpace(cuit) ||
                          new string(cuit.Where(char.IsDigit).ToArray()).Length == 11)
            .WithMessage("El CUIT debe tener 11 dígitos")
            .When(x => !string.IsNullOrEmpty(x.Cuit));

        RuleFor(x => x.Email)
            .EmailAddress().WithMessage("El email no es válido")
            .When(x => !string.IsNullOrEmpty(x.Email));
    }
}

public class ProveedorUpdateValidator : AbstractValidator<ProveedorUpdateDto>
{
    public ProveedorUpdateValidator()
    {
        RuleFor(x => x.RazonSocial)
            .NotEmpty().WithMessage("La razón social es requerida")
            .MaximumLength(150).WithMessage("La razón social no puede exceder 150 caracteres");

        RuleFor(x => x.Cuit)
            .Must(cuit => string.IsNullOrWhiteSpace(cuit) ||
                          new string(cuit.Where(char.IsDigit).ToArray()).Length == 11)
            .WithMessage("El CUIT debe tener 11 dígitos")
            .When(x => !string.IsNullOrEmpty(x.Cuit));

        RuleFor(x => x.Email)
            .EmailAddress().WithMessage("El email no es válido")
            .When(x => !string.IsNullOrEmpty(x.Email));
    }
}
