using Kiosco.Application.DTOs;
using Kiosco.Application.Helpers;
using Kiosco.Application.Interfaces;
using Kiosco.Application.Mappings;
using Kiosco.Domain.Entities;
using Kiosco.Domain.Exceptions;
using Kiosco.Domain.Interfaces;

namespace Kiosco.Application.Services;

public class RubroService : IRubroService
{
    private readonly IRubroRepository _repository;

    public RubroService(IRubroRepository repository)
    {
        _repository = repository;
    }

    public async Task<IEnumerable<RubroDto>> GetAllAsync()
    {
        var rubros = await _repository.GetAllAsync();
        return rubros.Select(r => r.ToDto());
    }

    public async Task<RubroDto?> GetByIdAsync(int id)
    {
        var rubro = await _repository.GetByIdAsync(id);
        return rubro?.ToDto();
    }

    public async Task<RubroDto> CreateAsync(RubroCreateDto dto)
    {
        // Normalización de textos tipeados a mano (misma regla que en la FE).
        var nombre = Texto.Normalizar(dto.Nombre);
        if (nombre.Length == 0)
            throw new BusinessRuleException("El nombre del rubro es requerido.");

        var existing = await _repository.GetByNameAsync(nombre);
        if (existing != null)
            throw new BusinessRuleException($"Ya existe un rubro con el nombre '{nombre}'.");

        var rubro = new Rubro
        {
            Nombre = nombre,
            // Rubro.Descripcion es requerido en el modelo: vacío → cadena vacía.
            Descripcion = string.IsNullOrWhiteSpace(dto.Descripcion)
                ? string.Empty
                : dto.Descripcion.Trim()
        };

        var created = await _repository.CreateAsync(rubro);
        return created.ToDto();
    }

    public async Task UpdateAsync(int id, RubroUpdateDto dto)
    {
        var rubro = await _repository.GetByIdAsync(id)
            ?? throw new EntityNotFoundException(nameof(Rubro), id);

        var nombre = Texto.Normalizar(dto.Nombre);
        if (nombre.Length == 0)
            throw new BusinessRuleException("El nombre del rubro es requerido.");

        var existing = await _repository.GetByNameAsync(nombre);
        if (existing != null && existing.Id != id)
            throw new BusinessRuleException($"Ya existe un rubro con el nombre '{nombre}'.");

        rubro.Nombre = nombre;
        rubro.Descripcion = string.IsNullOrWhiteSpace(dto.Descripcion)
            ? string.Empty
            : dto.Descripcion.Trim();

        await _repository.UpdateAsync(rubro);
    }

    public async Task DeleteAsync(int id)
    {
        if (!await _repository.ExistsAsync(id))
            throw new EntityNotFoundException(nameof(Rubro), id);

        await _repository.DeleteAsync(id);
    }
}
