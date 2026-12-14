using Library;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using System.Data.Entity;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.UIA3;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace LibraryTests
{
    [TestFixture]
    public class LibraryManagerTests
    {
        private LibraryManager m;
        [SetUp]
        public void Setup()
        {
            m = new LibraryManager();
            m.InitializeDefaultData();
        }
        [Test]
        public void AddBookDuplicateUdc()
        {
            Book b = new Book("004.4", "X", "Y", 2020, 1);
            Assert.Throws<LibraryException>(() => m.AddBook(b));
        }

        [Test]
        public void IssueLoanDecreasesAvailable()
        {
            int before = m.FindBook("53.01").Now;
            m.IssueLoan("53.01", 1);
            Assert.That(m.FindBook("53.01").Now, Is.EqualTo(before - 1));
        }
        [Test]
        public void ReturnLoanIncreasesAvailable()
        {
            Loan loan = m.IssueLoan("82-31", 1);
            m.ReturnLoan(loan.Id);
            Assert.That(m.FindBook("82-31").Now, Is.EqualTo(4));
        }
        [Test]
        public void ReturnReturnedLoan()
        {
            Loan loan = m.IssueLoan("82-31", 1);
            m.ReturnLoan(loan.Id);
            Assert.Throws<LibraryException>(() => m.ReturnLoan(loan.Id));
        }
        [Test]
        public void IssueLoanWhenNoCopies()
        {
            m.IssueLoan("61", 1);
            Assert.Throws<LibraryException>(() => m.IssueLoan("61", 2));
        }
        [Test]
        public void IssueLoanToBlockedReader()
        {
            Reader r = m.FindReader(1);
            r.IsActive = false;
            Assert.Throws<LibraryException>(() => m.IssueLoan("517.2", r.Id));
        }
        [Test]
        public void PenaltyIsZero()
        {
            Loan loan = m.IssueLoan("53.01", 2, 14);
            decimal pen = m.Penalty(loan.Id);
            Assert.That(pen, Is.EqualTo(0));
        }
        [Test]
        public void PenaltyIsPositive()
        {
            Loan loan = m.IssueLoan("53.01", 2, -5);
            decimal pen = m.Penalty(loan.Id);
            Assert.That(pen, Is.GreaterThan(0));
        }
        [Test]
        public void Integr_SaveAndLoadFromFile()
        {
            LibraryManager m1 = new LibraryManager();
            m1.InitializeDefaultData();
            m1.AddBook(new Book("888.8", "Тестовый Автор", "Проверка файла", 2024, 5));
            string testPath = "test_library.dat";
            m1.Save(testPath);
            LibraryManager m2 = new LibraryManager();
            m2.Load(testPath);
            Book loadedBook = m2.FindBook("888.8");
            Assert.That(loadedBook, Is.Not.Null, "Книга должна восстановиться из файла");
            Assert.That(loadedBook.Title, Is.EqualTo("Проверка файла"));
            Assert.That(loadedBook.Total, Is.EqualTo(5));
            if (System.IO.File.Exists(testPath))
            {
                System.IO.File.Delete(testPath);
            }
        }
        [Test]
        public void Integr_ExportImportCsv()
        {
            LibraryManager m1 = new LibraryManager();
            m1.InitializeDefaultData();
            m1.AddBook(new Book("777.7", "Автор CSV", "Книга для CSV", 2023, 3));
            string csvPath = "test_library.csv";
            m1.ExportCsv(csvPath);
            LibraryManager m2 = new LibraryManager();
            m2.ImportCsv(csvPath);
            Book loadedBook = m2.FindBook("777.7");
            Assert.That(loadedBook, Is.Not.Null, "Книга должна загрузиться из CSV");
            Assert.That(loadedBook.Author, Is.EqualTo("Автор CSV"));
            if (System.IO.File.Exists(csvPath))
            {
                System.IO.File.Delete(csvPath);
            }
        }
        [Test]
        [Apartment(ApartmentState.STA)]
        public void E2E_ApplicationStartsAndAddsBookThroughUI()
        {
            string exePath = Path.Combine(TestContext.CurrentContext.TestDirectory, "Проба.exe");
            Assert.That(exePath, Is.Not.Null.And.Not.Empty, "Укажи путь к Library.exe в переменной LIBRARY_EXE_PATH");
            Assert.That(File.Exists(exePath), Is.True, "Файл Library.exe не найден");
            string workDir = Path.Combine(Path.GetTempPath(), "LibraryE2E_" + Guid.NewGuid().ToString("N"));

            Directory.CreateDirectory(workDir);
            Process process = null;
            try
            {
                process = Process.Start(new ProcessStartInfo
                {
                    FileName = exePath,
                    WorkingDirectory = workDir,
                    UseShellExecute = true
                });

                Assert.That(process, Is.Not.Null, "Приложение не запустилось");
                using (var automation = new UIA3Automation())
                {
                    var app = Application.Attach(process);
                    var window = app.GetMainWindow(
                        automation,
                        TimeSpan.FromSeconds(15));
                    Assert.That(window, Is.Not.Null, "Главное окно библиотеки не открылось");
                    Assert.That(window.Title, Does.Contain("Библиотека"));
                    window.FindFirstDescendant(
                        cf => cf.ByAutomationId("textBox1"))
                        .AsTextBox().Text = "987.6";
                    window.FindFirstDescendant(
                        cf => cf.ByAutomationId("textBox2"))
                        .AsTextBox().Text = "E2E Автор";
                    window.FindFirstDescendant(
                        cf => cf.ByAutomationId("textBox3"))
                        .AsTextBox().Text = "E2E Проверка";
                    window.FindFirstDescendant(
                        cf => cf.ByAutomationId("textBox4"))
                        .AsTextBox().Text = "2024";
                    window.FindFirstDescendant(
                        cf => cf.ByAutomationId("textBox5"))
                        .AsTextBox().Text = "3";
                    window.FindFirstDescendant(
                        cf => cf.ByAutomationId("button1"))
                        .AsButton().Invoke();
                    Thread.Sleep(500);
                    var list = window.FindFirstDescendant(
                        cf => cf.ByAutomationId("listBox1"));
                    Assert.That(list, Is.Not.Null);
                    bool bookFound = list.FindAllChildren()
                        .Any(item => item.Name.Contains("E2E Проверка"));
                    Assert.That(bookFound, Is.True, "Добавленная через интерфейс книга не появилась в списке");
                }
            }
            finally
            {
                if (process != null)
                {
                    try
                    {
                        if (!process.HasExited)
                        {
                            process.CloseMainWindow();

                            if (!process.WaitForExit(5000))
                            {
                                process.Kill();
                                process.WaitForExit();
                            }
                        }
                    }
                    catch (InvalidOperationException)
                    {
                    }
                    finally
                    {
                        process.Dispose();
                    }
                }

                if (Directory.Exists(workDir))
                {
                    try
                    {
                        Directory.Delete(workDir, true);
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }
            }
        }
    }
}
