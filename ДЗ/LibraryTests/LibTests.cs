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
using System.Threading;
using System.Data.SqlClient;
using System.Xml.Linq;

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
        public void E2E_ApplicationStartsSavesToDatabaseAndRestarts()
        {
            string sourceDir = TestContext.CurrentContext.TestDirectory;

            string appDir = Path.Combine(
                Path.GetTempPath(),
                "LibraryE2E_" + Guid.NewGuid().ToString("N"));

            string dbName = "LibraryE2E_" + Guid.NewGuid().ToString("N");

            string connectionString =
                @"Data Source=(LocalDb)\MSSQLLocalDB;" +
                "Initial Catalog=" + dbName +
                ";Integrated Security=True";

            string masterConnectionString =
                @"Data Source=(LocalDb)\MSSQLLocalDB;" +
                "Initial Catalog=master;Integrated Security=True";
            Process process = null;

            try
            {
                Directory.CreateDirectory(appDir);

                CopyDirectory(sourceDir, appDir);

                string exePath = Path.Combine(appDir, "Проба.exe");
                string configPath = exePath + ".config";

                Assert.That(File.Exists(exePath), Is.True,
                    "Не найден файл П роба.exe");

                Assert.That(File.Exists(configPath), Is.True,
                    "Не найден файл конфигурации приложения");
                XDocument config = XDocument.Load(configPath);

                XElement connectionStrings =
                    config.Root.Element("connectionStrings");

                Assert.That(connectionStrings, Is.Not.Null,
                    "В конфигурации отсутствует connectionStrings");

                XElement defaultConnection =
                    connectionStrings.Elements("add")
                        .FirstOrDefault(x =>
                            (string)x.Attribute("name") == "DefaultConnection");

                Assert.That(defaultConnection, Is.Not.Null,
                    "Не найдена строка DefaultConnection");

                defaultConnection.SetAttributeValue(
                    "connectionString", connectionString);

                config.Save(configPath);
                using (var db = new LibraryDbContext(connectionString))
                {
                    db.Database.CreateIfNotExists();
                }

                using (var automation = new UIA3Automation())
                {
                    // Первый запуск приложения.
                    process = Process.Start(new ProcessStartInfo
                    {
                        FileName = exePath,
                        WorkingDirectory = appDir,
                        UseShellExecute = false
                    });

                    Assert.That(process, Is.Not.Null);

                    int firstProcessId = process.Id;

                    var app = Application.Attach(firstProcessId);

                    var window = app.GetMainWindow(
                        automation,
                        TimeSpan.FromSeconds(15));

                    Assert.That(window, Is.Not.Null,
                        "Главное окно приложения не открылось");
                    string testTitle = "E2E Test Book";
                    string testAuthor = "E2E Test Author";
                    var udcBox = window.FindFirstDescendant(cf => cf.ByAutomationId("textBox1"));
                    var authorBox = window.FindFirstDescendant(cf => cf.ByAutomationId("textBox2"));
                    var titleBox = window.FindFirstDescendant(cf => cf.ByAutomationId("textBox3"));
                    var yearBox = window.FindFirstDescendant(cf => cf.ByAutomationId("textBox4"));
                    var totalBox = window.FindFirstDescendant(cf => cf.ByAutomationId("textBox5"));

                    Assert.That(udcBox, Is.Not.Null, "Не найдено поле УДК");
                    Assert.That(authorBox, Is.Not.Null, "Не найдено поле автора");
                    Assert.That(titleBox, Is.Not.Null, "Не найдено поле названия книги");
                    Assert.That(yearBox, Is.Not.Null, "Не найдено поле года");
                    Assert.That(totalBox, Is.Not.Null, "Не найдено поле количества");

                    udcBox.AsTextBox().Enter("E2E-1");
                    authorBox.AsTextBox().Enter(testAuthor);
                    titleBox.AsTextBox().Enter(testTitle);
                    yearBox.AsTextBox().Enter("2024");
                    totalBox.AsTextBox().Enter("1");

                    var addButton = window.FindFirstDescendant(cf => cf.ByAutomationId("button1"));
                    Assert.That(addButton, Is.Not.Null, "Не найдена кнопка добавления книги");

                    addButton.AsButton().Invoke();

                    Thread.Sleep(1000);
                    CloseApplicationWithPrompt(
                        app,
                        automation,
                        firstProcessId,
                        "Да");

                    process = null;

                    using (var db = new LibraryDbContext(connectionString))
                    {
                        var savedBook = db.Books
                            .AsNoTracking()
                            .SingleOrDefault(b => b.Title == testTitle);

                        Assert.That(savedBook, Is.Not.Null,
                            "Книга не сохранилась в LocalDB");

                        Assert.That(savedBook.Author, Is.EqualTo(testAuthor));
                    }
                    string dataFile = Path.Combine(appDir, "library.dat");
                    Assert.That(File.Exists(dataFile), Is.True,
                        "Файл library.dat не был сохранён после первого запуска");
                    
                    // Второй запуск приложения.
                    process = Process.Start(new ProcessStartInfo
                    {
                        FileName = exePath,
                        WorkingDirectory = appDir,
                        UseShellExecute = false
                    });

                    Assert.That(process, Is.Not.Null);

                    int secondProcessId = process.Id;

                    var secondApp = Application.Attach(secondProcessId);

                    var secondWindow = secondApp.GetMainWindow(
                        automation,
                        TimeSpan.FromSeconds(15));

                    Assert.That(secondWindow, Is.Not.Null,
                        "Окно приложения не открылось после перезапуска");

                    var secondList = secondWindow.FindFirstDescendant(cf => cf.ByAutomationId("listBox1"));

                    Assert.That(secondList, Is.Not.Null,
                        "Не найден список книг после перезапуска");

                    bool bookFound = false;

                    foreach (var item in secondList.FindAllChildren())
                    {
                        string name = item.Name;

                        if (!string.IsNullOrEmpty(name) &&
                            name.Contains("E2E Test Book"))
                        {
                            bookFound = true;
                            break;
                        }
                    }
                    Assert.That(bookFound, Is.True, "Добавленная книга не отображается после перезапуска");
                    CloseApplicationWithPrompt(
                        secondApp,
                        automation,
                        secondProcessId,
                        "Нет");

                    process = null;
                }
            }
            finally
            {
                if (process != null)
                {
                    try
                    {
                        if (!process.HasExited)
                            process.Kill();
                    }
                    catch
                    {
                    }

                    process.Dispose();
                }
                try
                {
                    using (var connection =
                        new SqlConnection(masterConnectionString))
                    {
                        connection.Open();

                        using (var command = connection.CreateCommand())
                        {
                            command.CommandText =
                                "IF DB_ID(@dbName) IS NOT NULL " +
                                "BEGIN " +
                                "ALTER DATABASE [" + dbName + "] " +
                                "SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
                                "DROP DATABASE [" + dbName + "]; " +
                                "END";

                            command.Parameters.AddWithValue("@dbName", dbName);
                            command.ExecuteNonQuery();
                        }
                    }
                }
                catch
                {
                }
                try
                {
                    if (Directory.Exists(appDir))
                        Directory.Delete(appDir, true);
                }
                catch
                {
                }
            }
        }

        private void CloseApplicationWithPrompt(Application app,UIA3Automation automation,int processId,string answer)
        {
            var mainWindow = app.GetMainWindow(
                automation,
                TimeSpan.FromSeconds(10));

            Assert.That(mainWindow, Is.Not.Null,
                "Не найдено главное окно приложения");

            mainWindow.Close();

            bool clicked = false;

            for (int i = 0; i < 100; i++)
            {
                try
                {
                    foreach (var window in app.GetAllTopLevelWindows(automation))
                    {
                        try
                        {
                            var button = window.FindFirstDescendant(
                                cf => cf.ByName(answer));

                            if (button != null)
                            {
                                button.AsButton().Invoke();
                                clicked = true;
                                break;
                            }
                        }
                        catch (System.Runtime.InteropServices.COMException)
                        {
                        }
                    }

                    if (clicked)
                        break;
                }
                catch (System.Runtime.InteropServices.COMException)
                {
                }

                Thread.Sleep(100);
            }

            Assert.That(clicked, Is.True,
                "Не удалось нажать кнопку " + answer);
            bool exited = false;

            for (int i = 0; i < 100; i++)
            {
                try
                {
                    using (var currentProcess =
                        Process.GetProcessById(processId))
                    {
                        if (currentProcess.WaitForExit(100))
                        {
                            exited = true;
                            break;
                        }
                    }
                }
                catch (ArgumentException)
                {
                    exited = true;
                    break;
                }

                Thread.Sleep(100);
            }

            Assert.That(exited, Is.True,
                "Приложение не завершилось после закрытия окна");
        }

        private void CopyDirectory(string sourceDir, string destinationDir)
        {
            Directory.CreateDirectory(destinationDir);

            foreach (string file in Directory.GetFiles(sourceDir))
            {
                string destinationFile = Path.Combine(
                    destinationDir,
                    Path.GetFileName(file));

                File.Copy(file, destinationFile, true);
            }

            foreach (string directory in Directory.GetDirectories(sourceDir))
            {
                string destinationDirectory = Path.Combine(
                    destinationDir,
                    Path.GetFileName(directory));

                CopyDirectory(directory, destinationDirectory);
            }
        }

    }
}
