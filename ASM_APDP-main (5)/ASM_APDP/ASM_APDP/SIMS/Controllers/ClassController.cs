using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SIMS.DatabaseContext;
using SIMS.DatabaseContext.Entities;
using SIMS.Models;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System;

namespace SIMS.Controllers
{
    public class ClassController : Controller
    {
        private readonly SimDbContext _context;

        public ClassController(SimDbContext context)
        {
            _context = context;
        }

        // GET: Class
        public async Task<IActionResult> Index(string searchString)
        {
            var classesQuery = _context.Classes.AsQueryable();

            if (!string.IsNullOrEmpty(searchString))
            {
                classesQuery = classesQuery.Where(c =>
                    c.Name.Contains(searchString) ||
                    c.Schedule.Contains(searchString)
                );
            }

            var classes = await classesQuery.OrderBy(c => c.Name).ToListAsync();

            ViewData["CurrentFilter"] = searchString;

            return View(classes);
        }


        // GET: Class/Details/5
        public async Task<IActionResult> Details(long? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var @class = await _context.Classes.FirstOrDefaultAsync(c => c.Id == id);
            if (@class == null)
            {
                return NotFound();
            }

            var assignments = await _context.ClassAssignments
                .Where(ca => ca.ClassId == id)
                .Include(ca => ca.Student)
                .Include(ca => ca.Course)
                .OrderBy(ca => ca.Course.Name)
                .ThenBy(ca => ca.Student.FullName)
                .ToListAsync();

            var viewModel = new ClassDetailsViewModel
            {
                ClassId = @class.Id,
                ClassName = @class.Name,
                Schedule = @class.Schedule
            };

            var groupedByCourse = assignments.GroupBy(a => a.Course);

            foreach (var group in groupedByCourse)
            {
                if (group.Key != null)
                {
                    var studentsInfo = group.Select(a => a.Student).Where(s => s != null).Select(s => new ClassDetailsViewModel.StudentInfo
                    {
                        StudentId = s.StudentNumber,
                        FullName = s.FullName,
                        PhoneNumber = s.PhoneNumber
                    }).ToList();

                    viewModel.CourseRoster[group.Key.Name] = studentsInfo;
                }
            }

            return View(viewModel);
        }


        // GET: Class/Create
        public IActionResult Create()
        {
            return View();
        }

        // POST: Class/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("Name,Schedule")] Class @class)
        {
            if (await _context.Classes.AnyAsync(c => c.Name.ToUpper() == @class.Name.ToUpper()))
            {
                ModelState.AddModelError("Name", "A class with this name already exists.");
            }

            if (ModelState.IsValid)
            {
                _context.Add(@class);
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = "Class created successfully.";
                return RedirectToAction(nameof(Index));
            }
            return View(@class);
        }

        // GET: Class/Edit/5
        public async Task<IActionResult> Edit(long? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var @class = await _context.Classes.FindAsync(id);
            if (@class == null)
            {
                return NotFound();
            }
            return View(@class);
        }

        // POST: Class/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(long id, [Bind("Id,Name,Schedule")] Class @class)
        {
            if (id != @class.Id)
            {
                return NotFound();
            }

            if (await _context.Classes.AnyAsync(c => c.Name.ToUpper() == @class.Name.ToUpper() && c.Id != id))
            {
                ModelState.AddModelError("Name", "Another class with this name already exists.");
            }

            if (ModelState.IsValid)
            {
                try
                {
                    _context.Update(@class);
                    await _context.SaveChangesAsync();
                    TempData["SuccessMessage"] = "Class updated successfully.";
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!_context.Classes.Any(e => e.Id == @class.Id))
                    {
                        return NotFound();
                    }
                    else
                    {
                        throw;
                    }
                }
                return RedirectToAction(nameof(Index));
            }
            return View(@class);
        }

        // GET: Class/Delete/5
        public async Task<IActionResult> Delete(long? id)
        {
            if (id == null) return NotFound();

            var @class = await _context.Classes.FirstOrDefaultAsync(m => m.Id == id);
            if (@class == null) return NotFound();

            bool isAssigned = await _context.ClassAssignments.AnyAsync(ca => ca.ClassId == id);
            if (isAssigned)
            {
                ViewData["ErrorMessage"] = "This class cannot be deleted because it has students or teachers assigned to it. Please remove all assignments from this class first.";
            }
            else
            {
                bool hasAttendance = await _context.Attendances.AnyAsync(a => a.ClassId == id);
                if (hasAttendance)
                {
                    ViewData["WarningMessage"] = "This class is not currently assigned, but has historical attendance records. Deleting the class will also permanently delete these records.";
                }
            }

            return View(@class);
        }

        // POST: Class/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(long id)
        {
            var isAssigned = await _context.ClassAssignments.AnyAsync(ca => ca.ClassId == id);
            if (isAssigned)
            {
                TempData["ErrorMessage"] = "Deletion failed. This class is still assigned to students or teachers. Please remove all assignments first.";
                return RedirectToAction(nameof(Delete), new { id });
            }

            var @class = await _context.Classes.FindAsync(id);
            if (@class == null)
            {
                TempData["ErrorMessage"] = "Error: Class not found.";
                return RedirectToAction(nameof(Index));
            }

            using (var transaction = await _context.Database.BeginTransactionAsync())
            {
                try
                {
                    var attendances = _context.Attendances.Where(a => a.ClassId == id);
                    if (attendances.Any()) _context.Attendances.RemoveRange(attendances);

                    _context.Classes.Remove(@class);

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();

                    TempData["SuccessMessage"] = "The class and all its related data have been deleted successfully.";
                }
                catch (DbUpdateException ex)
                {
                    await transaction.RollbackAsync();
                    TempData["ErrorMessage"] = $"An error occurred while saving to the database. The class was not deleted. Details: {ex.InnerException?.Message ?? ex.Message}";
                    return RedirectToAction(nameof(Delete), new { id });
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    TempData["ErrorMessage"] = $"An unexpected error occurred. The class was not deleted. Details: {ex.Message}";
                    return RedirectToAction(nameof(Delete), new { id });
                }
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
