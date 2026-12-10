using Kiosco.Application.DTOs;
using Kiosco.Application.Helpers;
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

    public async Task<IEnumerable<ProveedorDto>> SearchAsync(string? razonSocial, string? cuit, bool? activo = null)
    {
        // El CUIT se guarda normalizado (sólo dígitos): el filtro se normaliza
        // igual para que "20-12345678-9" y "20123456789" encuentren lo mismo.
        var proveedores = await _repository.SearchAsync(razonSocial, NormalizarCuit(cuit), activo);
        return await ConCuentaAsync(proveedores.Select(p => p.ToDto()).ToList());
    }

    /// <summary>
    /// CUIT normalizado: sólo dígitos (se aceptan guiones o espacios al tipear).
    /// Vacío o sin dígitos → null (campo opcional).
    /// </summary>
    private static string? NormalizarCuit(string? cuit)
    {
        if (string.IsNullOrWhiteSpace(cuit))
            return null;
        var digitos = new string(cuit.Where(char.IsDigit).ToArray());
        return digitos.Length == 0 ? null : digitos;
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
        // Normalización de textos tipeados a mano (misma regla que en la FE).
        var razonSocial = Texto.Normalizar(dto.RazonSocial);
        if (razonSocial.Length == 0)
            throw new BusinessRuleException("La razón social es requerida.");

        var cuit = NormalizarCuit(dto.Cuit);
        if (cuit != null)
        {
            var existing = await _repository.GetByCuitAsync(cuit);
            if (existing != null)
                throw new BusinessRuleException($"Ya existe un proveedor con el CUIT '{cuit}'.");
        }

        var proveedor = new Proveedor
        {
            RazonSocial = razonSocial,
            Cuit = cuit,
            Telefono = NormalizarOpcional(dto.Telefono),
            Email = NormalizarOpcional(dto.Email),
            Direccion = NormalizarOpcional(dto.Direccion)
        };

        var created = await _repository.CreateAsync(proveedor);
        return created.ToDto();
    }

    /// <summary>Texto opcional: recortado, colapsado y vacío → null.</summary>
    private static string? NormalizarOpcional(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : Texto.Normalizar(valor);

    public async Task UpdateAsync(int id, ProveedorUpdateDto dto)
    {
        var proveedor = await _repository.GetByIdAsync(id)
            ?? throw new EntityNotFoundException(nameof(Proveedor), id);

        var razonSocial = Texto.Normalizar(dto.RazonSocial);
        if (razonSocial.Length == 0)
            throw new BusinessRuleException("La razón social es requerida.");

        var cuit = NormalizarCuit(dto.Cuit);
        if (cuit != null)
        {
            var existing = await _repository.GetByCuitAsync(cuit);
            if (existing != null && existing.Id != id)
                throw new BusinessRuleException($"Ya existe un proveedor con el CUIT '{cuit}'.");
        }

        proveedor.RazonSocial = razonSocial;
        proveedor.Cuit = cuit;
        proveedor.Telefono = NormalizarOpcional(dto.Telefono);
        proveedor.Email = NormalizarOpcional(dto.Email);
        proveedor.Direccion = NormalizarOpcional(dto.Direccion);

        await _repository.UpdateAsync(proveedor);
    }

    public async Task DeleteAsync(int id)
    {
        if (!await _repository.ExistsAsync(id))
            throw new EntityNotFoundException(nameof(Proveedor), id);

        await _repository.DeleteAsync(id);
    }

    public async Task<ProveedorDto> ReactivarAsync(int id)
    {
        var proveedor = await _repository.GetByIdAsync(id)
            ?? throw new EntityNotFoundException(nameof(Proveedor), id);

        // El mismo registro: no se cambian datos, relaciones, deudas ni historial.
        if (!proveedor.Activo)
        {
            proveedor.Activo = true;
            await _repository.UpdateAsync(proveedor);
        }

        return proveedor.ToDto();
    }
}
