using Kiosco.Application.DTOs;
using Kiosco.Application.Interfaces;
using Kiosco.Application.Mappings;
using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Domain.Interfaces;

namespace Kiosco.Application.Services;

public class ProveedorService : IProveedorService
{
    private readonly IProveedorRepository _repository;
    private readonly IPagoProveedorService _pagoService;

    public ProveedorService(IProveedorRepository repository, IPagoProveedorService pagoService)
    {
        _repository = repository;
        _pagoService = pagoService;
    }

    public async Task<IEnumerable<ProveedorDto>> GetAllAsync()
    {
        var proveedores = await _repository.GetAllAsync();
        return await ConCuentaAsync(proveedores.Select(p => p.ToDto()).ToList());
    }

    public async Task<ProveedorDto?> GetByIdAsync(int id)
    {
        var proveedor = await _repository.GetByIdAsync(id);
        if (proveedor == null)
            return null;

        var dtos = await ConCuentaAsync(new List<ProveedorDto> { proveedor.ToDto() });
        return dtos[0];
    }

    public async Task<IEnumerable<ProveedorDto>> SearchAsync(string? razonSocial, string? cuit)
    {
        var proveedores = await _repository.SearchAsync(razonSocial, cuit);
        return await ConCuentaAsync(proveedores.Select(p => p.ToDto()).ToList());
    }

    /// <summary>
    /// Completa saldo pendiente, estado de cuenta y última compra con la misma
    /// lógica que la cuenta corriente (una sola consulta agrupada para todos).
    /// </summary>
    private async Task<List<ProveedorDto>> ConCuentaAsync(List<ProveedorDto> dtos)
    {
        if (dtos.Count == 0)
            return dtos;

        var resumenes = (await _pagoService.GetResumenSaldosAsync())
            .ToDictionary(r => r.ProveedorId);

        foreach (var dto in dtos)
        {
            if (!resumenes.TryGetValue(dto.Id, out var resumen))
                continue;

            dto.SaldoPendiente = resumen.SaldoPendiente;
            dto.EstadoCuenta = resumen.EstadoCuenta;
            dto.FechaUltimaCompra = resumen.FechaUltimaCompra;
        }

        return dtos;
    }

    public async Task<ProveedorDto> CreateAsync(ProveedorCreateDto dto)
    {
        if (!string.IsNullOrWhiteSpace(dto.Cuit))
        {
            var existing = await _repository.GetByCuitAsync(dto.Cuit);
            if (existing != null)
                throw new BusinessRuleException($"Ya existe un proveedor con el CUIT '{dto.Cuit}'.");
        }

        var proveedor = new Proveedor
        {
            RazonSocial = dto.RazonSocial,
            Cuit = dto.Cuit,
            Telefono = dto.Telefono,
            Email = dto.Email,
            Direccion = dto.Direccion
        };

        var created = await _repository.CreateAsync(proveedor);
        return created.ToDto();
    }

    public async Task UpdateAsync(int id, ProveedorUpdateDto dto)
    {
        var proveedor = await _repository.GetByIdAsync(id)
            ?? throw new EntityNotFoundException(nameof(Proveedor), id);

        if (!string.IsNullOrWhiteSpace(dto.Cuit))
        {
            var existing = await _repository.GetByCuitAsync(dto.Cuit);
            if (existing != null && existing.Id != id)
                throw new BusinessRuleException($"Ya existe un proveedor con el CUIT '{dto.Cuit}'.");
        }

        proveedor.RazonSocial = dto.RazonSocial;
        proveedor.Cuit = dto.Cuit;
        proveedor.Telefono = dto.Telefono;
        proveedor.Email = dto.Email;
        proveedor.Direccion = dto.Direccion;

        await _repository.UpdateAsync(proveedor);
    }

    public async Task DeleteAsync(int id)
    {
        if (!await _repository.ExistsAsync(id))
            throw new EntityNotFoundException(nameof(Proveedor), id);

        await _repository.DeleteAsync(id);
    }
}
