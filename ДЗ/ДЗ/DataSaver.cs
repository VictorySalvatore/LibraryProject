using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Library
{
    public interface LibraryStorage
    {
        void Save(List<Book> books, List<Reader> readers, List<Loan> loans);
    }
    internal class DataSaver : LibraryStorage
    {
        public void Save(List<Book> books, List<Reader> readers, List<Loan> loans)
        {
            using (var db = new LibraryDbContext())
            using (var transaction = db.Database.BeginTransaction())
            {
                db.Database.ExecuteSqlCommand("DELETE FROM Loans");
                db.Database.ExecuteSqlCommand("DELETE FROM Books");
                db.Database.ExecuteSqlCommand("DELETE FROM Readers");

                db.Books.AddRange(books);
                db.Readers.AddRange(readers);
                db.Loans.AddRange(loans);

                db.SaveChanges();
                transaction.Commit();
            }
        }
    }
}
