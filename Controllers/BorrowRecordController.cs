using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using InventoryMvcApp.Data;
using InventoryMvcApp.Models;
namespace InventoryMvcApp.Controllers;

public class BorrowRecordsController : Controller
{
    private readonly AppDbContext _context;
    public BorrowRecordsController(AppDbContext context) => _context = context;

    private async Task LoadLists(int? borrowerId = null, int? equipmentId = null)
    {
        var borrowers = await _context.Borrowers.OrderBy(b => b.FullName).ToListAsync();
        ViewBag.BorrowerId = new SelectList(
            borrowers.Select(b => new { b.Id, Label = $"{b.FullName} ({b.IdNumber})" }),
            "Id", "Label", borrowerId);

        var equipments = await _context.Equipments.OrderBy(e => e.ItemName).ToListAsync();
        ViewBag.EquipmentId = new SelectList(
            equipments.Select(e => new
            {
                e.Id,
                Label = $"{e.ItemName} ({e.AssetTag}) - {e.AvailableStock} available" +
                        (e.IsOperational ? "" : " - UNDER REPAIR")
            }),
            "Id", "Label", equipmentId);
    }

    public async Task<IActionResult> Index()
    {
        var records = await _context.BorrowRecords
            .Include(b => b.Borrower)
            .Include(b => b.Equipment)
            .OrderByDescending(b => b.BorrowDate)
            .ThenByDescending(b => b.Id)
            .ToListAsync();
        return View(records);
    }

    public async Task<IActionResult> Create()
    {
        await LoadLists();
        return View(new BorrowRecord());
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(BorrowRecord record)
    {
        var equipment = await _context.Equipments.FindAsync(record.EquipmentId);

        if (equipment == null)
        {
            ModelState.AddModelError(nameof(BorrowRecord.EquipmentId), "Please select equipment.");
        }
        else
        {
            if (!equipment.IsOperational)
            {
                ModelState.AddModelError(string.Empty,
                    $"{equipment.ItemName} is under repair and cannot be borrowed.");
            }
            else if (equipment.AvailableStock < record.Quantity)
            {
                ModelState.AddModelError(nameof(BorrowRecord.Quantity),
                    $"Not enough stock. Only {equipment.AvailableStock} unit(s) of {equipment.ItemName} available.");
            }
        }

        if (!ModelState.IsValid)
        {
            await LoadLists(record.BorrowerId, record.EquipmentId);
            return View(record);
        }

        record.IsReturned = false;
        equipment!.AvailableStock -= record.Quantity;

        _context.BorrowRecords.Add(record);
        await _context.SaveChangesAsync();

        TempData["Success"] = $"Borrowed {record.Quantity} x {equipment.ItemName}. Remaining stock: {equipment.AvailableStock}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Return(int id)
    {
        var record = await _context.BorrowRecords
            .Include(b => b.Equipment)
            .FirstOrDefaultAsync(b => b.Id == id);
        if (record == null) return NotFound();

        if (!record.IsReturned && record.Equipment != null)
        {
            record.IsReturned = true;
            record.Equipment.AvailableStock = Math.Min(
                record.Equipment.AvailableStock + record.Quantity,
                record.Equipment.TotalQuantity);
            await _context.SaveChangesAsync();
            TempData["Success"] = $"Returned {record.Quantity} x {record.Equipment.ItemName}. Stock is now {record.Equipment.AvailableStock}.";
        }

        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Delete(int id)
    {
        var record = await _context.BorrowRecords
            .Include(b => b.Borrower)
            .Include(b => b.Equipment)
            .FirstOrDefaultAsync(b => b.Id == id);
        return record == null ? NotFound() : View(record);
    }

    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var record = await _context.BorrowRecords
            .Include(b => b.Equipment)
            .FirstOrDefaultAsync(b => b.Id == id);

        if (record != null)
        {
            if (!record.IsReturned && record.Equipment != null)
            {
                record.Equipment.AvailableStock = Math.Min(
                    record.Equipment.AvailableStock + record.Quantity,
                    record.Equipment.TotalQuantity);
            }
            _context.BorrowRecords.Remove(record);
            await _context.SaveChangesAsync();
        }
        return RedirectToAction(nameof(Index));
    }
}