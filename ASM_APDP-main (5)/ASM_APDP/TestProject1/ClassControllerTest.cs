using Xunit;
using Microsoft.EntityFrameworkCore;
using SIMS.DatabaseContext;
using SIMS.Controllers;
using SIMS.DatabaseContext.Entities;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SIMS.Models;
using System;
using Moq;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Http;

namespace TestProject1
{
    public class ClassControllerTests : IDisposable
    {
        private readonly DbContextOptions<SimDbContext> _dbOptions;
        private readonly SimDbContext _context;
        private readonly ClassController _controller;

        public ClassControllerTests()
        {
            _dbOptions = new DbContextOptionsBuilder<SimDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            _context = new SimDbContext(_dbOptions);
            SeedDatabase().Wait();

            _controller = new ClassController(_context);

            var httpContext = new DefaultHttpContext();
            _controller.TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>());
        }

        private async Task SeedDatabase()
        {
            await _context.Database.EnsureCreatedAsync();

            // COURSES
            var courses = new List<Course>
            {
                new Course { Id = 1, Name = "Math" },
                new Course { Id = 2, Name = "Physics" },
                new Course { Id = 3, Name = "Chemistry" },
                new Course { Id = 5, Name = "Literature" },
                new Course { Id = 7, Name = "Geography" },
                new Course { Id = 9, Name = "PE" },
                new Course { Id = 10, Name = "Website Design..." },
                new Course { Id = 11, Name = "Toán 12" },
                new Course { Id = 16, Name = "English" }
            };
            _context.Courses.AddRange(courses);

            // CLASSES
            var classes = new List<Class>
            {
                new Class { Id = 1, Name = "Class A", Schedule = "Mon AM", CourseId = 1 },
                new Class { Id = 5, Name = "Class E", Schedule = "Fri AM", CourseId = 5 },
                new Class { Id = 7, Name = "Class G", Schedule = "Tue PM", CourseId = 7 }
            };
            _context.Classes.AddRange(classes);

            // Unassigned class for testing delete
            var unassignedClass = new Class { Id = 100, Name = "Unassigned Class", Schedule = "N/A" };
            _context.Classes.Add(unassignedClass);

            // STUDENTS
            var students = new List<Student>
            {
                new Student { Id = 11, UserId = 44, StudentNumber = "student1", FullName = "doanduc" },
                new Student { Id = 12, UserId = 45, StudentNumber = "student2", FullName = "student2" },
                new Student { Id = 15, UserId = 52, StudentNumber = "bh000032", FullName = "quang" },
                new Student { Id = 16, UserId = 54, StudentNumber = "BH01583", FullName = "Nguyen Duy Kh..." }
            };
            _context.Students.AddRange(students);

            // TEACHERS
            var teachers = new List<Teacher>
            {
                new Teacher { Id = 6, UserId = 46, TeacherNumber = "teacher1", FullName = "teacher1" },
                new Teacher { Id = 7, UserId = 47, TeacherNumber = "teacher2", FullName = "teacher2" },
                new Teacher { Id = 8, UserId = 50, TeacherNumber = "teacher4", FullName = "linh" },
                new Teacher { Id = 9, UserId = 53, TeacherNumber = "bh000032", FullName = "trieunt" }
            };
            _context.Teachers.AddRange(teachers);

            // ASSIGNMENTS
            _context.ClassAssignments.Add(new ClassAssignment { ClassId = 1, CourseId = 1, StudentId = 11 });
            _context.ClassAssignments.Add(new ClassAssignment { ClassId = 5, CourseId = 5, StudentId = 12 });
            _context.ClassAssignments.Add(new ClassAssignment { ClassId = 7, CourseId = 7, StudentId = 15 });

            await _context.SaveChangesAsync();
        }

        public void Dispose()
        {
            _context.Dispose();
        }

        [Fact]
        public async Task Index_NoSearchString_ReturnsAllClasses()
        {
            var result = await _controller.Index(null);

            var view = Assert.IsType<ViewResult>(result);
            var model = Assert.IsAssignableFrom<List<Class>>(view.Model);

            Assert.Equal(4, model.Count);
        }

        [Theory]
        [InlineData("Class", 3)]
        [InlineData("Class A", 1)]
        [InlineData("Class E", 1)]
        [InlineData("XYZ", 0)]
        public async Task Index_WithSearchString_ReturnsFilteredClasses(string search, int count)
        {
            var result = await _controller.Index(search);

            var view = Assert.IsType<ViewResult>(result);
            var model = Assert.IsAssignableFrom<List<Class>>(view.Model);

            Assert.Equal(count, model.Count);
        }

        [Fact]
        public async Task Details_WithValidId_ReturnsClassDetailsViewModelWithRoster()
        {
            var result = await _controller.Details(1);

            var view = Assert.IsType<ViewResult>(result);
            var model = Assert.IsAssignableFrom<ClassDetailsViewModel>(view.Model);

            Assert.Equal(1, model.ClassId);
            Assert.Equal("Class A", model.ClassName);

            Assert.True(model.CourseRoster.ContainsKey("Math"));
            Assert.Single(model.CourseRoster["Math"]);
            Assert.Contains(model.CourseRoster["Math"], s => s.FullName == "doanduc");
        }

        [Fact]
        public async Task Create_Post_WithValidModel_AddsClassAndRedirects()
        {
            var newClass = new Class { Name = "New Class", Schedule = "Sat 9AM" };

            var result = await _controller.Create(newClass);

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Index", redirect.ActionName);
            Assert.Equal(5, _context.Classes.Count());
            Assert.NotNull(_controller.TempData["SuccessMessage"]);
        }

        [Fact]
        public async Task Edit_Post_WithValidId_UpdatesClassAndRedirects()
        {
            var c = await _context.Classes.FindAsync(5L);
            c.Name = "Updated Class E";

            var result = await _controller.Edit(5L, c);

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Index", redirect.ActionName);

            var updated = await _context.Classes.FindAsync(5L);
            Assert.Equal("Updated Class E", updated.Name);
        }

        [Fact]
        public async Task Delete_Get_ForAssignedClass_ShowsErrorMessage()
        {
            var result = await _controller.Delete(1L);

            var view = Assert.IsType<ViewResult>(result);
            Assert.NotNull(view.ViewData["ErrorMessage"]);
        }

        [Fact]
        public async Task DeleteConfirmed_DeletesUnassignedClass()
        {
            var result = await _controller.DeleteConfirmed(100L);

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Index", redirect.ActionName);
            Assert.Equal(3, _context.Classes.Count());
        }

        [Fact]
        public async Task DeleteConfirmed_ForAssignedClass_FailsAndRedirects()
        {
            var result = await _controller.DeleteConfirmed(1L);

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Delete", redirect.ActionName);
            Assert.Equal(4, _context.Classes.Count());
        }
    }
}
