using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using SIMS.Controllers;
using SIMS.DatabaseContext;
using SIMS.DatabaseContext.Entities;
using SIMS.Models.Student;
using SIMS.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Xunit;

namespace TestProject1
{
    public class StudentControllerTests : IDisposable
    {
        private readonly SimDbContext _context;
        private readonly Mock<UserManager<ApplicationUser>> _mockUserManager;
        private readonly StudentController _controller;

        private readonly ApplicationUser _studentUser = new ApplicationUser
        {
            Id = 44, // user_id of doanduc
            UserName = "doanduc@example.com"
        };

        private readonly Student _studentProfile = new Student
        {
            Id = 11, // student_id
            UserId = 44,
            FullName = "doanduc",
            StudentNumber = "student1"
        };

        public StudentControllerTests()
        {
            var options = new DbContextOptionsBuilder<SimDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

            _context = new SimDbContext(options);

            var store = new Mock<IUserStore<ApplicationUser>>();
            _mockUserManager = new Mock<UserManager<ApplicationUser>>(store.Object, null, null, null, null, null, null, null, null);
            _mockUserManager.Setup(m => m.GetUserAsync(It.IsAny<ClaimsPrincipal>()))
                .ReturnsAsync(_studentUser);

            SeedDatabase().Wait();

            _controller = new StudentController(_context, _mockUserManager.Object);

            var user = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.Name, _studentUser.UserName)
            }, "mock"));

            _controller.ControllerContext = new ControllerContext()
            {
                HttpContext = new DefaultHttpContext() { User = user }
            };
        }

        private async Task SeedDatabase()
        {
            await _context.Database.EnsureCreatedAsync();

            // USERS
            var users = new List<ApplicationUser>
            {
                _studentUser, // doanduc
                new ApplicationUser { Id = 45, UserName = "student2@example.com" },
                new ApplicationUser { Id = 52, UserName = "quang@example.com" },
                new ApplicationUser { Id = 54, UserName = "nguyenduykh@example.com" },
                new ApplicationUser { Id = 46, UserName = "teacher1@example.com" },
                new ApplicationUser { Id = 47, UserName = "teacher2@example.com" },
                new ApplicationUser { Id = 50, UserName = "linh@example.com" },
                new ApplicationUser { Id = 53, UserName = "trieunt@example.com" }
            };
            _context.Users.AddRange(users);

            // STUDENTS
            var students = new List<Student>
            {
                _studentProfile, // doanduc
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

            // CLASS ASSIGNMENTS
            _context.ClassAssignments.AddRange(
                new ClassAssignment { StudentId = 11, TeacherId = 6, ClassId = 1, CourseId = 1 }, // doanduc in Class A (Math) with teacher1
                new ClassAssignment { StudentId = 12, TeacherId = 7, ClassId = 5, CourseId = 5 }, // student2 in Class E (Literature) with teacher2
                new ClassAssignment { StudentId = 15, TeacherId = 9, ClassId = 7, CourseId = 7 }  // quang in Class G (Geography) with trieunt
            );

            // ATTENDANCE
            _context.Attendances.AddRange(
                new Attendance { StudentId = 11, ClassId = 1, CourseId = 1, AttendanceDate = DateTime.Today, Status = "Present" },
                new Attendance { StudentId = 11, ClassId = 1, CourseId = 1, AttendanceDate = DateTime.Today.AddDays(-1), Status = "Late" },
                new Attendance { StudentId = 12, ClassId = 5, CourseId = 5, AttendanceDate = DateTime.Today, Status = "Absent" }
            );

            await _context.SaveChangesAsync();
        }

        public void Dispose() => _context.Dispose();


        [Fact]
        public async Task Index_Admin_ReturnsFilteredStudents()
        {
            var result = await _controller.Index("student1"); // Search for doanduc
            var view = Assert.IsType<ViewResult>(result);
            var model = Assert.IsAssignableFrom<List<StudentListViewModel>>(view.Model);
            Assert.Single(model);
            Assert.Equal("doanduc", model.First().FullName);
        }

        [Fact]
        public async Task Index_Admin_ReturnsAllStudents()
        {
            var result = await _controller.Index(null);
            var view = Assert.IsType<ViewResult>(result);
            var model = Assert.IsAssignableFrom<List<StudentListViewModel>>(view.Model);
            Assert.Equal(4, model.Count); // We seeded 4 students
        }

        [Fact]
        public async Task Schedule_Student_ReturnsCorrectSchedule()
        {
            var result = await _controller.Schedule();
            var view = Assert.IsType<ViewResult>(result);
            var model = Assert.IsAssignableFrom<List<StudentScheduleViewModel>>(view.Model);

            Assert.Single(model);
            Assert.Equal("Class A", model[0].ClassName);
            Assert.Equal("Math", model[0].CourseName);
            Assert.Equal("teacher1", model[0].TeacherName);
        }

        [Fact]
        public async Task AttendanceReport_ReturnsCorrectReport()
        {
            var result = await _controller.AttendanceReport();
            var view = Assert.IsType<ViewResult>(result);
            var model = Assert.IsAssignableFrom<StudentAttendanceReportViewModel>(view.Model);

            Assert.Equal(2, model.TotalRecords); // Seeded 2 attendance records for doanduc
            Assert.Equal(1, model.PresentCount);
            Assert.Equal(1, model.LateCount);
            Assert.Equal(0, model.AbsentCount);
        }
    }
}
