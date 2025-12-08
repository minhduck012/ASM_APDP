using Microsoft.AspNetCore.Mvc;
using SIMS.Models;
using Microsoft.AspNetCore.Identity;
using SIMS.DatabaseContext.Entities;
using System.Threading.Tasks;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using SIMS.DatabaseContext;
using System;
using System.Collections.Generic;
using Microsoft.Data.SqlClient;
using System.Globalization;

namespace SIMS.Controllers
{
    public class AccountsController : Controller
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole<long>> _roleManager;
        private readonly SimDbContext _context;

        public AccountsController(
            UserManager<ApplicationUser> userManager,
            RoleManager<IdentityRole<long>> roleManager,
            SimDbContext context)
        {
            _userManager = userManager;
            _roleManager = roleManager;
            _context = context;
        }

        #region Create Actions

        private async Task<string> GenerateNextProfileIdAsync(string role)
        {
            string prefix = "";
            int nextNumber = 1;

            if (role == "Student")
            {
                prefix = "BH";
                var studentNumbers = await _context.Students
                    .Where(s => s.StudentNumber.StartsWith(prefix))
                    .Select(s => s.StudentNumber)
                    .ToListAsync();

                if (studentNumbers.Any())
                {
                    int maxNumber = studentNumbers
                        .Select(numStr => int.TryParse(numStr.Substring(prefix.Length), out int number) ? number : 0)
                        .DefaultIfEmpty(0)
                        .Max();
                    nextNumber = maxNumber + 1;
                }
            }
            else if (role == "Teacher")
            {
                prefix = "GV";
                var teacherNumbers = await _context.Teachers
                    .Where(t => t.TeacherNumber.StartsWith(prefix))
                    .Select(t => t.TeacherNumber)
                    .ToListAsync();

                if (teacherNumbers.Any())
                {
                    int maxNumber = teacherNumbers
                        .Select(numStr => int.TryParse(numStr.Substring(prefix.Length), out int number) ? number : 0)
                        .DefaultIfEmpty(0)
                        .Max();
                    nextNumber = maxNumber + 1;
                }
            }

            return $"{prefix}{nextNumber:D5}";
        }

        [HttpGet]
        public async Task<IActionResult> CreateStudent()
        {
            var model = new CreateAccountViewModel
            {
                Role = "Student",
                ProfileId = await GenerateNextProfileIdAsync("Student")
            };
            return View("Create", model);
        }

        [HttpGet]
        public async Task<IActionResult> CreateTeacher()
        {
            var model = new CreateAccountViewModel
            {
                Role = "Teacher",
                ProfileId = await GenerateNextProfileIdAsync("Teacher")
            };
            return View("Create", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CreateAccountViewModel model)
        {
            ModelState.Remove(nameof(model.DateOfBirth));
            ModelState.Remove(nameof(model.Gender));
            ModelState.Remove(nameof(model.Address));
            ModelState.Remove(nameof(model.PhoneNumber));

            // Custom Validation Rules
            if (model.UserName != null && model.UserName.Length < 6)
            {
                ModelState.AddModelError(nameof(model.UserName), "Username must be at least 6 characters long.");
            }

            if (model.Password != null)
            {
                if (model.Password.Length < 8)
                {
                    ModelState.AddModelError(nameof(model.Password), "Password must be at least 8 characters long.");
                }
                if (!model.Password.Any(char.IsUpper))
                {
                    ModelState.AddModelError(nameof(model.Password), "Password must contain at least one uppercase letter.");
                }
                if (!model.Password.Any(c => !char.IsLetterOrDigit(c)))
                {
                    ModelState.AddModelError(nameof(model.Password), "Password must contain at least one special character.");
                }
            }

            if (model.FullName != null && model.FullName.Any(char.IsDigit))
            {
                ModelState.AddModelError(nameof(model.FullName), "Full Name cannot contain numbers.");
            }

            if (!string.IsNullOrEmpty(model.PhoneNumber) && model.PhoneNumber.Length != 10)
            {
                ModelState.AddModelError(nameof(model.PhoneNumber), "Phone Number must be 10 characters long.");
            }

            if (await _userManager.Users.AnyAsync(u => u.UserName == model.UserName))
            {
                ModelState.AddModelError(nameof(model.UserName), "Username already exists.");
            }

            if (await _userManager.Users.AnyAsync(u => u.Email == model.Email))
            {
                ModelState.AddModelError(nameof(model.Email), "Email already exists.");
            }

            if (!ModelState.IsValid)
            {
                if (string.IsNullOrEmpty(model.ProfileId) || !(model.ProfileId.StartsWith("BH") || model.ProfileId.StartsWith("GV")))
                {
                    model.ProfileId = await GenerateNextProfileIdAsync(model.Role);
                }
                return View(model);
            }

            var user = new ApplicationUser
            {
                UserName = model.UserName,
                Email = model.Email
            };

            var result = await _userManager.CreateAsync(user, model.Password);

            if (result.Succeeded)
            {
                if (!string.IsNullOrWhiteSpace(model.Role))
                {
                    if (!await _roleManager.RoleExistsAsync(model.Role))
                    {
                        await _roleManager.CreateAsync(new IdentityRole<long>(model.Role));
                    }
                    await _userManager.AddToRoleAsync(user, model.Role);
                }

                Student student = null;
                Teacher teacher = null;

                if (model.Role == "Student")
                {
                    student = new Student
                    {
                        UserId = user.Id,
                        StudentNumber = model.ProfileId,
                        FullName = model.FullName, // This is now required
                        DateOfBirth = model.DateOfBirth,
                        Gender = model.Gender ?? "", // Set to empty string if null
                        Address = model.Address ?? "", // Set to empty string if null
                        PhoneNumber = model.PhoneNumber ?? "" // Set to empty string if null
                    };
                    _context.Students.Add(student);
                }
                else if (model.Role == "Teacher")
                {
                    teacher = new Teacher
                    {
                        UserId = user.Id,
                        TeacherNumber = model.ProfileId,
                        FullName = model.FullName, // This is now required
                        DateOfBirth = model.DateOfBirth,
                        Gender = model.Gender ?? "", // Set to empty string if null
                        Address = model.Address ?? "", // Set to empty string if null
                        PhoneNumber = model.PhoneNumber ?? "" // Set to empty string if null
                    };
                    _context.Teachers.Add(teacher);
                }

                int maxRetries = 5;
                for (int i = 0; i < maxRetries; i++)
                {
                    try
                    {
                        await _context.SaveChangesAsync();
                        TempData["SuccessMessage"] = $"Account {user.UserName} has been created with Profile ID {model.ProfileId}.";
                        return RedirectToAction("ManageUsers");
                    }
                    catch (DbUpdateException ex) when (ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2627 || sqlEx.Number == 2601))
                    {
                        if (i >= maxRetries - 1)
                        {
                            ModelState.AddModelError(string.Empty, "Failed to create account due to a persistent database conflict. Please try again.");
                            await _userManager.DeleteAsync(user);
                            return View(model);
                        }

                        var currentId = model.ProfileId;
                        var prefix = new string(currentId.TakeWhile(char.IsLetter).ToArray());
                        var numberPartString = new string(currentId.SkipWhile(char.IsLetter).ToArray());

                        if (int.TryParse(numberPartString, out int number))
                        {
                            number++;
                            model.ProfileId = $"{prefix}{number:D5}";
                        }
                        else
                        {
                            _context.Entry(student ?? (object)teacher).State = EntityState.Detached;
                            model.ProfileId = await GenerateNextProfileIdAsync(model.Role);
                            if (student != null) { student.StudentNumber = model.ProfileId; _context.Students.Add(student); } else { teacher.TeacherNumber = model.ProfileId; _context.Teachers.Add(teacher); }
                            continue;
                        }

                        if (student != null)
                        {
                            student.StudentNumber = model.ProfileId;
                        }
                        else if (teacher != null)
                        {
                            teacher.TeacherNumber = model.ProfileId;
                        }
                    }
                }
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }

            return View(model);
        }


        #endregion

        #region Edit Actions

        [HttpGet]
        public async Task<IActionResult> Edit(long id)
        {
            var user = await _userManager.FindByIdAsync(id.ToString());
            if (user == null) return NotFound();

            var roles = await _userManager.GetRolesAsync(user);
            var role = roles.FirstOrDefault();

            var model = new EditUserViewModel
            {
                Id = user.Id,
                UserName = user.UserName,
                Email = user.Email,
                Role = role
            };

            if (role == "Student")
            {
                var student = await _context.Students.FirstOrDefaultAsync(s => s.UserId == user.Id);
                if (student != null)
                {
                    model.ProfileId = student.StudentNumber;
                    model.FullName = student.FullName;
                    model.DateOfBirth = student.DateOfBirth;
                    model.Gender = student.Gender;
                    model.Address = student.Address;
                    model.PhoneNumber = student.PhoneNumber;
                }
            }
            else if (role == "Teacher")
            {
                var teacher = await _context.Teachers.FirstOrDefaultAsync(t => t.UserId == user.Id);
                if (teacher != null)
                {
                    model.ProfileId = teacher.TeacherNumber;
                    model.FullName = teacher.FullName;
                    model.DateOfBirth = teacher.DateOfBirth;
                    model.Gender = teacher.Gender;
                    model.Address = teacher.Address;
                    model.PhoneNumber = teacher.PhoneNumber;
                }
            }

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(EditUserViewModel model)
        {
            var user = await _userManager.FindByIdAsync(model.Id.ToString());
            if (user == null) return NotFound();

            // Custom Validation Rules
            if (model.UserName != null && model.UserName.Length < 6)
            {
                ModelState.AddModelError(nameof(model.UserName), "Username must be at least 6 characters long.");
            }

            if (model.FullName != null && model.FullName.Any(char.IsDigit))
            {
                ModelState.AddModelError(nameof(model.FullName), "Full Name cannot contain numbers.");
            }

            if (!string.IsNullOrEmpty(model.PhoneNumber) && model.PhoneNumber.Length != 10)
            {
                ModelState.AddModelError(nameof(model.PhoneNumber), "Phone Number must be 10 characters long.");
            }

            bool passwordChanged = false;
            bool isPasswordChangeAttempt = !string.IsNullOrEmpty(model.OldPassword) ||
                                           !string.IsNullOrEmpty(model.NewPassword) ||
                                           !string.IsNullOrEmpty(model.ConfirmNewPassword);

            if (isPasswordChangeAttempt)
            {
                if (string.IsNullOrEmpty(model.OldPassword))
                {
                    ModelState.AddModelError(nameof(model.OldPassword), "Current password is required to change your password.");
                }
                else
                {
                    var passwordCheck = await _userManager.CheckPasswordAsync(user, model.OldPassword);
                    if (!passwordCheck)
                    {
                        ModelState.AddModelError(nameof(model.OldPassword), "Incorrect current password.");
                    }
                }

                if (string.IsNullOrEmpty(model.NewPassword))
                {
                    ModelState.AddModelError(nameof(model.NewPassword), "New password is required.");
                }
                else
                {
                    // Custom Password Validation Rules
                    if (model.NewPassword.Length < 8)
                    {
                        ModelState.AddModelError(nameof(model.NewPassword), "Password must be at least 8 characters long.");
                    }
                    if (!model.NewPassword.Any(char.IsUpper))
                    {
                        ModelState.AddModelError(nameof(model.NewPassword), "Password must contain at least one uppercase letter.");
                    }
                    if (!model.NewPassword.Any(c => !char.IsLetterOrDigit(c)))
                    {
                        ModelState.AddModelError(nameof(model.NewPassword), "Password must contain at least one special character.");
                    }
                }

                if (model.NewPassword != model.ConfirmNewPassword)
                {
                    ModelState.AddModelError(nameof(model.ConfirmNewPassword), "The new password and confirmation password do not match.");
                }

                if (ModelState.IsValid)
                {
                    var changePasswordResult = await _userManager.ChangePasswordAsync(user, model.OldPassword, model.NewPassword);
                    if (changePasswordResult.Succeeded)
                    {
                        passwordChanged = true;
                    }
                    else
                    {
                        foreach (var error in changePasswordResult.Errors)
                        {
                            ModelState.AddModelError(string.Empty, error.Description);
                        }
                    }
                }
            }

            if (await _userManager.Users.AnyAsync(u => u.UserName == model.UserName && u.Id != model.Id))
            {
                ModelState.AddModelError(nameof(model.UserName), "Username already exists.");
            }

            if (await _userManager.Users.AnyAsync(u => u.Email == model.Email && u.Id != model.Id))
            {
                ModelState.AddModelError(nameof(model.Email), "Email already exists.");
            }

            if (model.Role == "Student" && await _context.Students.AnyAsync(s => s.StudentNumber == model.ProfileId && s.UserId != model.Id))
            {
                ModelState.AddModelError(nameof(model.ProfileId), "Profile ID already exists for another student.");
            }
            else if (model.Role == "Teacher" && await _context.Teachers.AnyAsync(t => t.TeacherNumber == model.ProfileId && t.UserId != model.Id))
            {
                ModelState.AddModelError(nameof(model.ProfileId), "Profile ID already exists for another teacher.");
            }

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            user.Email = model.Email;
            user.UserName = model.UserName;
            var updateResult = await _userManager.UpdateAsync(user);

            if (!updateResult.Succeeded)
            {
                foreach (var error in updateResult.Errors) { ModelState.AddModelError(string.Empty, error.Description); }
                return View(model);
            }

            bool isProfileInfoProvided = !string.IsNullOrWhiteSpace(model.FullName) ||
                             !string.IsNullOrWhiteSpace(model.Address) ||
                             !string.IsNullOrWhiteSpace(model.PhoneNumber) ||
                             model.DateOfBirth.HasValue ||
                             !string.IsNullOrWhiteSpace(model.Gender) ||
                             !string.IsNullOrWhiteSpace(model.ProfileId);

            if (isProfileInfoProvided)
            {
                if (model.Role == "Student")
                {
                    var student = await _context.Students.FirstOrDefaultAsync(s => s.UserId == user.Id);
                    if (student == null)
                    {
                        student = new Student { UserId = user.Id };
                        _context.Students.Add(student);
                    }
                    student.StudentNumber = model.ProfileId;
                    student.FullName = model.FullName;
                    student.DateOfBirth = model.DateOfBirth;
                    student.Gender = model.Gender;
                    student.Address = model.Address;
                    student.PhoneNumber = model.PhoneNumber;
                }
                else if (model.Role == "Teacher")
                {
                    var teacher = await _context.Teachers.FirstOrDefaultAsync(t => t.UserId == user.Id);
                    if (teacher == null)
                    {
                        teacher = new Teacher { UserId = user.Id };
                        _context.Teachers.Add(teacher);
                    }
                    teacher.TeacherNumber = model.ProfileId;
                    teacher.FullName = teacher.FullName;
                    teacher.DateOfBirth = model.DateOfBirth;
                    teacher.Gender = model.Gender;
                    teacher.Address = model.Address;
                    teacher.PhoneNumber = model.PhoneNumber;
                }

                await _context.SaveChangesAsync();
            }

            if (passwordChanged)
            {
                TempData["SuccessMessage"] = "User information and password updated successfully.";
            }
            else
            {
                TempData["SuccessMessage"] = "User information updated successfully.";
            }

            return RedirectToAction(nameof(ManageUsers));
        }

        #endregion

        #region Delete Actions

        [HttpGet]
        public async Task<IActionResult> Delete(long id)
        {
            var user = await _userManager.FindByIdAsync(id.ToString());
            if (user == null) return NotFound();

            var roles = await _userManager.GetRolesAsync(user);
            var role = roles.FirstOrDefault();

            string warningMessage = null;
            bool showWarning = false;

            if (role == "Student")
            {
                var student = await _context.Students.FirstOrDefaultAsync(s => s.UserId == user.Id);
                if (student != null)
                {
                    var isEnrolled = await _context.ClassAssignments.AnyAsync(ca => ca.StudentId == student.Id);
                    if (isEnrolled)
                    {
                        showWarning = true;
                        warningMessage = "This student is currently enrolled in one or more classes. Deleting this user will also remove them from all classes. Do you want to proceed?";
                    }
                }
            }
            else if (role == "Teacher")
            {
                var teacher = await _context.Teachers.FirstOrDefaultAsync(t => t.UserId == user.Id);
                if (teacher != null)
                {
                    var isAssigned = await _context.ClassAssignments.AnyAsync(ca => ca.TeacherId == teacher.Id);
                    if (isAssigned)
                    {
                        showWarning = true;
                        warningMessage = "This teacher is currently assigned to one or more classes. Deleting this user will remove their assignments. Do you want to proceed?";
                    }
                }
            }

            ViewData["ShowClassWarning"] = showWarning;
            ViewData["WarningText"] = warningMessage;

            var model = new DeleteUserViewModel
            {
                Id = user.Id,
                UserName = user.UserName,
                Email = user.Email,
                Role = role
            };

            return View(model);
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(long id)
        {
            var user = await _userManager.FindByIdAsync(id.ToString());
            if (user == null)
            {
                TempData["ErrorMessage"] = "User not found.";
                return RedirectToAction(nameof(ManageUsers));
            }

            using (var transaction = await _context.Database.BeginTransactionAsync())
            {
                try
                {
                    var roles = await _userManager.GetRolesAsync(user);
                    var role = roles.FirstOrDefault();

                    if (role == "Student")
                    {
                        var student = await _context.Students.FirstOrDefaultAsync(s => s.UserId == user.Id);
                        if (student != null)
                        {
                            var attendances = _context.Attendances.Where(a => a.StudentId == student.Id);
                            if (attendances.Any()) _context.Attendances.RemoveRange(attendances);

                            var assignments = _context.ClassAssignments.Where(ca => ca.StudentId == student.Id);
                            if (assignments.Any()) _context.ClassAssignments.RemoveRange(assignments);

                            _context.Students.Remove(student);
                        }
                    }
                    else if (role == "Teacher")
                    {
                        var teacher = await _context.Teachers.FirstOrDefaultAsync(t => t.UserId == user.Id);
                        if (teacher != null)
                        {
                            var attendances = _context.Attendances.Where(a => a.TeacherId == teacher.Id);
                            if (attendances.Any()) _context.Attendances.RemoveRange(attendances);

                            var assignments = _context.ClassAssignments.Where(ca => ca.TeacherId == teacher.Id);
                            if (assignments.Any()) _context.ClassAssignments.RemoveRange(assignments);

                            _context.Teachers.Remove(teacher);
                        }
                    }

                    await _context.SaveChangesAsync();

                    if (roles.Any())
                    {
                        var removeRolesResult = await _userManager.RemoveFromRolesAsync(user, roles);
                        if (!removeRolesResult.Succeeded)
                        {
                            await transaction.RollbackAsync();
                            var errors = string.Join(", ", removeRolesResult.Errors.Select(e => e.Description));
                            TempData["ErrorMessage"] = $"Failed to remove user roles: {errors}";
                            return RedirectToAction(nameof(ManageUsers));
                        }
                    }

                    var result = await _userManager.DeleteAsync(user);
                    if (result.Succeeded)
                    {
                        await transaction.CommitAsync();
                        TempData["SuccessMessage"] = $"User {user.UserName} and all related data have been deleted successfully.";
                    }
                    else
                    {
                        await transaction.RollbackAsync();
                        var errors = string.Join(", ", result.Errors.Select(e => e.Description));
                        TempData["ErrorMessage"] = $"Failed to delete user: {errors}";
                    }
                }
                catch (DbUpdateException ex)
                {
                    await transaction.RollbackAsync();
                    TempData["ErrorMessage"] = $"An error occurred while saving to the database: {ex.InnerException?.Message ?? ex.Message}";
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync();
                    TempData["ErrorMessage"] = $"An unexpected error occurred: {ex.Message}";
                }
            }

            return RedirectToAction(nameof(ManageUsers));
        }

        #endregion

        #region Manage Users & Teachers

        public async Task<IActionResult> ManageUsers(string role = "All", string searchString = "")
        {
            var allUsers = await _userManager.Users.ToListAsync();
            var allStudents = await _context.Students.ToDictionaryAsync(s => s.UserId, s => s.PhoneNumber);
            var allTeachers = await _context.Teachers.ToDictionaryAsync(t => t.UserId, t => t.PhoneNumber);

            var model = new List<UserListItemViewModel>();

            foreach (var u in allUsers)
            {
                var roles = await _userManager.GetRolesAsync(u);
                var primaryRole = roles.FirstOrDefault() ?? string.Empty;

                if (!string.Equals(role, "All", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(primaryRole, role, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string phoneNumber = string.Empty;
                if (primaryRole == "Student" && allStudents.ContainsKey(u.Id))
                {
                    phoneNumber = allStudents[u.Id];
                }
                else if (primaryRole == "Teacher" && allTeachers.ContainsKey(u.Id))
                {
                    phoneNumber = allTeachers[u.Id];
                }


                if (!string.IsNullOrEmpty(searchString))
                {
                    bool matchesSearch = (u.UserName != null && u.UserName.Contains(searchString, StringComparison.OrdinalIgnoreCase)) ||
                                         (u.Email != null && u.Email.Contains(searchString, StringComparison.OrdinalIgnoreCase)) ||
                                         u.Id.ToString().Contains(searchString) ||
                                         (!string.IsNullOrEmpty(phoneNumber) && phoneNumber.Contains(searchString));

                    if (!matchesSearch)
                    {
                        continue;
                    }
                }

                model.Add(new UserListItemViewModel
                {
                    Id = u.Id,
                    UserName = u.UserName ?? string.Empty,
                    Email = u.Email ?? string.Empty,
                    Role = primaryRole,
                    PhoneNumber = phoneNumber ?? "N/A"
                });
            }

            ViewData["ActiveRoleFilter"] = role ?? "All";
            ViewData["CurrentFilter"] = searchString;
            ViewData["UsersCount"] = model.Count;
            return View(model.OrderBy(u => u.UserName).ToList());
        }


        public async Task<IActionResult> ManageTeachers(string searchString = "")
        {
            return await ManageUsers("Teacher", searchString);
        }

        #endregion
    }
}
