using Inventory_Management_System.Domain.Entities;
using Inventory_Management_System.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Inventory_Management_System.API.Controllers;

[ApiController]
[Route("api/v1/categories")]
public sealed class CategoriesController(ApplicationDbContext db) : ControllerBase
{
    [HttpGet]
    [Authorize]
    public async Task<IActionResult> GetAll(CancellationToken cancellationToken) =>
        Ok(await db.Categories.AsNoTracking().OrderBy(category => category.Name).ToListAsync(cancellationToken));

    [HttpGet("{id:int}")]
    [Authorize]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken)
    {
        var category = await db.Categories.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        return category is null ? NotFound() : Ok(category);
    }

    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Create(CategoryRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        if (await db.Categories.AnyAsync(category => category.Name == name, cancellationToken))
            return Conflict(new { message = "Category name already exists." });
        var category = new Category { Name = name, Description = request.Description?.Trim() };
        db.Categories.Add(category);
        await db.SaveChangesAsync(cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = category.Id }, category);
    }

    [HttpPut("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Update(int id, CategoryRequest request, CancellationToken cancellationToken)
    {
        var category = await db.Categories.FindAsync([id], cancellationToken);
        if (category is null) return NotFound();
        var name = request.Name.Trim();
        if (await db.Categories.AnyAsync(item => item.Id != id && item.Name == name, cancellationToken))
            return Conflict(new { message = "Category name already exists." });
        category.Name = name;
        category.Description = request.Description?.Trim();
        await db.SaveChangesAsync(cancellationToken);
        return Ok(category);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var category = await db.Categories.Include(item => item.Products).SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (category is null) return NotFound();
        if (category.Products.Count != 0) return Conflict(new { message = "Referenced categories cannot be deleted." });
        db.Categories.Remove(category);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    public sealed record CategoryRequest(string Name, string? Description);
}
