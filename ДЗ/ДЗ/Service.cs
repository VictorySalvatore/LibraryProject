using System;
using System.Collections.Generic;
using System.Data.Entity;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Formatters.Binary;
using System.Text;
using System.Threading.Tasks;

namespace Library
{
    public interface LibraryService 
    {
        event EventHandler DataChanged;
        List<Book> Books { get; }
        List<Reader> Readers { get; }
        List<Loan> Loans { get; }
        Book FindBook(string udc);
        Reader FindReader(int id);
        void AddBook(Book b);
        void UpdateBook(string udc, string author, string title, int year, int newTotal);
        void RemoveBook(string udc);
        void AddReader(Reader r);
        void UpdateReader(Reader r);
        void RemoveReader(int id);
        Loan IssueLoan(string udc, int readerId, int days = 14);
        void ReturnLoan(int id);
        decimal Penalty(int id);
        List<Loan> Overdue();
        string BuildOverdueReportText();
        void Save(string path);
        void Load(string path);
        void ExportCsv(string path);
        void ImportCsv(string path);
        void InitializeDefaultData();
        void SaveToDatabase();
    }
    public class LibraryManager : LibraryService
    {
        private List<Book> books = new List<Book>();
        private List<Reader> readers = new List<Reader>();
        private List<Loan> loans = new List<Loan>();
        private LibraryFactory factory = new DefLibraryFactory();
        private readonly LoanService loanService;
        private int nextReaderId = 1;
        private int nextLoanId = 1;
        public event EventHandler DataChanged;
        private Report cachedReport;
        private readonly LibraryStorage storage;
        private readonly CsvCatalogService csvCatalog;
        private readonly LibraryFileService fileService;
        public LibraryManager() : this(new DataSaver())
        {
        }
        public LibraryManager(LibraryStorage storage)
        {
            this.storage = storage ?? throw new ArgumentNullException(nameof(storage));
            this.csvCatalog = new CsvCatalogService();
            this.fileService = new LibraryFileService();
            this.loanService = new LoanService(new ProgressivePenalty());
            books = new List<Book>();
            readers = new List<Reader>();
            loans = new List<Loan>();

            cachedReport = new CachedReport(new RealReport(loans));
        }
        public List<Book> Books // копии для защиты
        {
            get
            {
                List<Book> res = new List<Book>();
                for (int i = 0; i < books.Count; i++) res.Add(books[i]);
                return res;
            }
        }
        public List<Reader> Readers
        {
            get
            {
                List<Reader> res = new List<Reader>();
                for (int i = 0; i < readers.Count; i++) res.Add(readers[i]);
                return res;
            }
        }
        public List<Loan> Loans
        {
            get
            {
                List<Loan> res = new List<Loan>();
                for (int i = 0; i < loans.Count; i++) res.Add(loans[i]);
                return res;
            }
        }
        // Книги
        public Book FindBook(string udc)
        {
            for (int i = 0; i < books.Count; i++)
            {
                if (books[i].UDC == udc) return books[i];
            }
            return null;
        }
        public void AddBook(Book b)
        {
            if (b == null) return;
            Book exist = this.FindBook(b.UDC);
            if (exist != null) throw new LibraryException("Книга с УДК " + b.UDC + " уже есть");
            books.Add(b);
            Logger.I.Log("INFO", "Добавили книгу " + b.UDC);
            if (cachedReport is CachedReport) ((CachedReport)cachedReport).InvalidateCache();
            OnChanged();
        }

        public void UpdateBook(string udc, string author, string title, int year, int newTotal)
        {
            Book exist = this.FindBook(udc);
            if (exist == null) throw new LibraryException("Книга не найдена");
            try
            {
                exist.UpdateInfo(author, title, year, newTotal);
            }
            catch (InvalidOperationException ex)
            {
                throw new LibraryException(ex.Message);
            }

            if (cachedReport is CachedReport) ((CachedReport)cachedReport).InvalidateCache();
            OnChanged();
        }

        public void RemoveBook(string udc)
        {
            Book b = this.FindBook(udc);
            if (b == null) throw new LibraryException("Книга не найдена");
            if (loans.Any(l => l.BookUdc == udc))
                throw new LibraryException("Нельзя удалить книгу: она присутствует в истории выдач.");
            books.Remove(b);
            if (cachedReport is CachedReport) ((CachedReport)cachedReport).InvalidateCache();
            OnChanged();
        }
        // Читатели
        public Reader FindReader(int id)
        {
            for (int i = 0; i < readers.Count; i++)
            {
                if (readers[i].Id == id) return readers[i];
            }
            return null;
        }
        public void AddReader(Reader r)
        {
            if (r == null) return;
            r.Id = nextReaderId;
            nextReaderId = nextReaderId + 1;
            readers.Add(r);
            OnChanged();
        }
        public void UpdateReader(Reader r)
        {
            Reader exist = this.FindReader(r.Id);
            if (exist == null) throw new ReaderNotFoundException(r.Id);
            exist.FullName = r.FullName;
            exist.Phone = r.Phone;
            exist.Email = r.Email;
            exist.IsActive = r.IsActive;
            OnChanged();
        }
        public void RemoveReader(int id)
        {
            Reader r = this.FindReader(id);
            if (r == null) throw new ReaderNotFoundException(id);
            if (loans.Any(l => l.ReaderId == id))
                throw new LibraryException("Нельзя удалить читателя: он присутствует в истории выдач.");
            readers.Remove(r);
            OnChanged();
        }
        // Выдачи
        public Loan IssueLoan(string udc, int readerId, int days = 14)
        {
            Loan loan = loanService.IssueLoan(
                udc,
                readerId,
                days,
                nextLoanId,
                readers,
                loans,
                this.FindBook,
                this.FindReader);
            nextLoanId += 1;
            Logger.I.Log("INFO", "Выдали " + udc + " читателю " + readerId);

            if (cachedReport is CachedReport)
                ((CachedReport)cachedReport).InvalidateCache();

            OnChanged();
            return loan;
        }
        public void ReturnLoan(int id)
        {
            loanService.ReturnLoan(id, loans, this.FindBook);
            if (cachedReport is CachedReport)
                ((CachedReport)cachedReport).InvalidateCache();
            OnChanged();
        }
        public decimal Penalty(int id)
        {
            return loanService.Penalty(id, loans);
        }
        // отчет
        public List<Loan> Overdue()
        {
            return cachedReport.Build();
        }
        public string BuildOverdueReportText()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== Просрочки ===");
            sb.AppendLine("Сформирован: " + DateTime.Now.ToString("dd.MM.yyyy HH:mm"));
            List<Loan> ov = this.Overdue();
            ov.Sort(delegate (Loan a, Loan b) // по убыв.
            {
                return b.DaysOverdue.CompareTo(a.DaysOverdue);
            });
            int count = 0;
            foreach (Loan l in ov)
            {
                Reader r = this.FindReader(l.ReaderId);
                Book bk = this.FindBook(l.BookUdc);
                string fio = "?";
                if (r != null)
                {
                    fio = r.FullName;
                }
                string title = "?";
                if (bk != null)
                {
                    title = bk.Title;
                }
                decimal penSum = loanService.Calculate(l);
                string penStr = penSum.ToString("C"); // деньги
                string line = fio + " | " + title + " [" + l.BookUdc + "] | " + l.DaysOverdue + " дн. | штраф " + penStr;
                sb.AppendLine(line);
                count += 1;
            }
            sb.AppendLine("Всего просрочено: " + count);
            return sb.ToString();
        }
        // Файлы
        public void Save(string path)
        {
            fileService.Save(path, books, readers, loans);
        }

        public void Load(string path)
        {
            LibraryData data = fileService.Load(path);

            books = data.Books;
            readers = data.Readers;
            loans = data.Loans;

            if (readers.Count > 0)
                nextReaderId = readers[readers.Count - 1].Id + 1;

            if (loans.Count > 0)
                nextLoanId = loans[loans.Count - 1].Id + 1;

            cachedReport = new CachedReport(new RealReport(loans));
            OnChanged();
        }
        public void SaveToDatabase()
        {
            storage.Save(books, readers, loans);
        }
        public void ExportCsv(string path)
        {
            csvCatalog.Export(path, books);
        }
        public void ImportCsv(string path)
        {
            books = csvCatalog.Import(path, loans);
            cachedReport = new CachedReport(new RealReport(loans));
            OnChanged();
        }
        public void InitializeDefaultData()
        {
            books.Clear(); readers.Clear(); loans.Clear();
            cachedReport = new CachedReport(new RealReport(loans));
            nextReaderId = 1; nextLoanId = 1;
            books.Add(new Book("004.4", "Иванов И.И.", "Программирование на C#", 2020, 5));
            books.Add(new Book("517.2", "Петров П.П.", "Математический анализ", 2019, 3));
            books.Add(new Book("53.01", "Джордж С.С.", "Песнь льда и пламени", 2021, 2));
            books.Add(new Book("82-31", "Смирнова А.А.", "Русская литература", 2018, 4));
            books.Add(new Book("61", "Козлова Е.Е.", "Гарри Поттер", 2022, 1));
            Reader r1 = factory.NewReader(nextReaderId, "Алексей Мирный", "T-001", "+7 900 111-22-33", "a@mail.ru");
            nextReaderId++;
            Reader r2 = factory.NewReader(nextReaderId, "Мария Половинчик", "T-002", "+7 900 666-33-44", "m@mail.ru");
            nextReaderId++;
            readers.Add(r1); 
            readers.Add(r2);
            this.IssueLoan("004.4", 1, -5);
            this.IssueLoan("517.2", 2, 10);
            OnChanged();
        }
        protected void OnChanged()
        {
            if (this.DataChanged != null) this.DataChanged(this, EventArgs.Empty);
        }
    }
    internal sealed class CsvCatalogService
    {
        public void Export(string path, List<Book> books)
        {
            BookCsv adapter = new BookCsv();
            File.WriteAllText(path, adapter.Ser(books), Encoding.UTF8);
        }

        public List<Book> Import(string path, List<Loan> loans)
        {
            BookCsv adapter = new BookCsv();

            List<Book> loadedBooks = adapter.Des(File.ReadAllText(path, Encoding.UTF8));
            for (int i = 0; i < loadedBooks.Count; i++)
            {
                Book book = loadedBooks[i];
                int activeLoans = 0;

                for (int j = 0; j < loans.Count; j++)
                {
                    if (loans[j].BookUdc == book.UDC &&
                        loans[j].IsReturned == false)
                    {
                        activeLoans++;
                    }
                }

                int expectedNow = book.Total - activeLoans;
                if (expectedNow < 0)
                    expectedNow = 0;

                book.RestoreAvailable(expectedNow);
            }
            foreach (Loan loan in loans)
            {
                if (!loan.IsReturned &&
                    !loadedBooks.Any(b => b.UDC == loan.BookUdc))
                {
                    throw new LibraryException("Нельзя импортировать CSV: отсутствует книга "+ loan.BookUdc);
                }
            }
            return loadedBooks;
        }
    }
    internal sealed class LibraryData
    {
        public List<Book> Books { get; set; }
        public List<Reader> Readers { get; set; }
        public List<Loan> Loans { get; set; }
        public LibraryData(
            List<Book> books,
            List<Reader> readers,
            List<Loan> loans)
        {
            Books = books;
            Readers = readers;
            Loans = loans;
        }
    }

    internal sealed class LibraryFileService
    {
        public void Save(
            string path,
            List<Book> books,
            List<Reader> readers,
            List<Loan> loans)
        {
            try
            {
                BinaryFormatter bf = new BinaryFormatter();

                using (FileStream fs = new FileStream(path, FileMode.Create))
                {
                    object[] data = { books, readers, loans };
                    bf.Serialize(fs, data);
                }
            }
            catch (Exception ex)
            {
                throw new LibraryException(
                    "Ошибка сохранения: " + ex.Message);
            }
        }

        public LibraryData Load(string path)
        {
            try
            {
                BinaryFormatter bf = new BinaryFormatter();
                object[] data;

                using (FileStream fs = new FileStream(path, FileMode.Open))
                {
                    data = (object[])bf.Deserialize(fs);
                }

                return new LibraryData(
                    (List<Book>)data[0],
                    (List<Reader>)data[1],
                    (List<Loan>)data[2]);
            }
            catch (Exception ex)
            {
                throw new LibraryException(
                    "Ошибка загрузки: " + ex.Message);
            }
        }
    }
    internal sealed class LoanService
    {
        private readonly PenaltyStrategy penalty;

        public LoanService(PenaltyStrategy penalty)
        {
            this.penalty = penalty ??
                throw new ArgumentNullException(nameof(penalty));
        }
        public Loan IssueLoan(
            string udc,
            int readerId,
            int days,
            int nextLoanId,
            List<Reader> readers,
            List<Loan> loans,
            Func<string, Book> findBook,
            Func<int, Reader> findReader)
        {
            Book book = findBook(udc);
            Reader reader = findReader(readerId);

            IssueHandler handler = new BookCheck();
            handler.Next(new ReaderCheck());

            string error = handler.Check(book, reader);

            if (error != null)
                throw new LibraryException(error);

            for (int i = 0; i < loans.Count; i++)
            {
                if (loans[i].BookUdc == udc &&
                    loans[i].ReaderId == readerId &&
                    loans[i].IsReturned == false)
                {
                    throw new DuplicateLoanException(udc, readerId);
                }
            }

            Loan loan = new LoanBuilder()
                .WithId(nextLoanId)
                .ForBook(udc)
                .ForReader(readerId)
                .Term(days)
                .Build();

            loans.Add(loan);
            book.TakeOne();

            return loan;
        }

        public void ReturnLoan(
            int id,
            List<Loan> loans,
            Func<string, Book> findBook)
        {
            Loan loan = FindLoan(id, loans);

            if (loan == null)
                throw new LibraryException("Выдача не найдена");

            if (loan.IsReturned)
                throw new LibraryException("Эта книга уже возвращена");

            Book book = findBook(loan.BookUdc);

            if (book == null)
                throw new LibraryException("Книга не найдена");

            try
            {
                book.ReturnOne();
            }
            catch (InvalidOperationException ex)
            {
                throw new LibraryException(ex.Message);
            }

            loan.ReturnedAt = DateTime.Now;
        }

        public decimal Penalty(int id, List<Loan> loans)
        {
            Loan loan = FindLoan(id, loans);

            if (loan == null)
                throw new LibraryException("Выдача не найдена");

            return Calculate(loan);
        }

        public decimal Calculate(Loan loan)
        {
            return penalty.Calc(loan.DaysOverdue);
        }

        private Loan FindLoan(int id, List<Loan> loans)
        {
            for (int i = 0; i < loans.Count; i++)
            {
                if (loans[i].Id == id)
                    return loans[i];
            }

            return null;
        }
    }
}