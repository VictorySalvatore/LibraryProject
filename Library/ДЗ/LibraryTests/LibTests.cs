using Library;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using System.Data.Entity;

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
        public void E2E_FullWork()
        {
            LibraryManager m = new LibraryManager();
            m.InitializeDefaultData();
            Book b = new Book("111.1", "Автор", "Сквозной тест", 2023, 2);
            m.AddBook(b);
            Loan loan = m.IssueLoan("111.1", 1, 14);
            Assert.That(m.FindBook("111.1").Now, Is.EqualTo(1));
            m.ReturnLoan(loan.Id);
            Assert.That(m.FindBook("111.1").Now, Is.EqualTo(2));
        }
    }
}
