using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using BudgetManagementModule.Common;

namespace BudgetManagementModule.Services
{
    using Book = BudgetDetailEngine.Book;
    using Card = BudgetDetailEngine.Card;
    using Fact = BudgetDetailEngine.Fact;

    /// <summary>Şirket ve yıl kitaplarının oturum önbelleği. Kilit ve damga buradadır.</summary>
    static class BudgetDetailCache
    {
        const int BookCap = 32;
        const int CoreCap = 8;
        static readonly object BookGate = new object();
        static readonly List<HeldBook> HeldBooks = new List<HeldBook>();
        static readonly List<CompanyCore> HeldCores = new List<CompanyCore>();
        static int BookStamp;

        sealed class HeldBook
        {
            public int CompanyId;
            public int Year;
            public bool ActualReady;
            public bool SignedGc;
            public string Projects;
            public Book Book;
        }

        /// <summary>Kart, tonaj, kur ve gelir. Gider proje anahtarına bağlıdır, burada yoktur.</summary>
        sealed class CompanyCore
        {
            public int CompanyId;
            public int Year;
            public bool ActualReady;
            public bool Signed;
            public Book Core;
        }

        internal static Book Load(int companyId, int year, bool actualReady)
        {
            return Load(companyId, year, actualReady, null, false);
        }

        /// <summary>Bütçe Detay Raporu. Fiili GÇ tutarı borç eksi alacaktır, eksi net durur.</summary>
        internal static Book LoadDetail(int companyId, int year, bool actualReady)
        {
            return Load(companyId, year, actualReady, null, true);
        }

        internal static void Forget(int companyId, int year)
        {
            lock (BookGate)
            {
                BookStamp++;
                HeldBooks.RemoveAll(held => held.CompanyId == companyId && held.Year == year);
                HeldCores.RemoveAll(core => core.CompanyId == companyId && core.Year == year);
            }
        }

        internal static string[] TryExpenseProjectCodes(int companyId, int year)
        {
            lock (BookGate)
            {
                Book held = FindBook(companyId, year, true, "*", false);
                if (held != null && held.ProjectsKnown)
                    return held.ProjectCodes.ToArray();
            }
            return null;
        }

        internal static Book Load(int companyId, int year, bool actualReady, IReadOnlyCollection<string> expenseProjects, bool signedGc = false)
        {
            if (companyId <= 0 || year <= 0)
                return new Book { Year = year, ActualReady = actualReady };
            ActualStamp.Refresh(companyId, year);
            string projects = ProjectKey(expenseProjects);
            int stamp;
            lock (BookGate)
            {
                Book hit = FindBook(companyId, year, actualReady, projects, signedGc);
                if (hit != null)
                    return hit;
                Book sliced = TrySlice(companyId, year, actualReady, expenseProjects, projects);
                if (sliced != null)
                    return sliced;
                stamp = BookStamp;
            }
            Book created = Assemble(companyId, year, actualReady, expenseProjects, projects, stamp, signedGc);
            lock (BookGate)
            {
                if (stamp != BookStamp)
                    return created;
                Book hit = FindBook(companyId, year, actualReady, projects, signedGc);
                if (hit != null)
                    return hit;
                Hold(companyId, year, actualReady, projects, signedGc, created);
                return created;
            }
        }

        static Book Assemble(int companyId, int year, bool actualReady, IReadOnlyCollection<string> expenseProjects, string projects, int stamp, bool signedGc)
        {
            Book budgetSeed = null;
            Book coreSeed = null;
            bool budgetCore = false;
            lock (BookGate)
            {
                if (actualReady)
                {
                    Book budget = FindBook(companyId, year, false, projects, false);
                    if (budget != null)
                        budgetSeed = CopyBook(budget);
                }
                if (budgetSeed == null)
                {
                    Book core = FindCore(companyId, year, actualReady, signedGc);
                    if (core != null)
                        coreSeed = CopyBook(core);
                    else if (actualReady)
                    {
                        Book prior = FindCore(companyId, year, false, false);
                        if (prior != null)
                        {
                            coreSeed = CopyBook(prior);
                            budgetCore = true;
                        }
                    }
                }
            }
            if (budgetSeed != null)
            {
                budgetSeed.ActualReady = true;
                ReadActual(budgetSeed, companyId, year, expenseProjects, signedGc);
                StoreCore(companyId, year, true, budgetSeed, stamp, signedGc);
                return budgetSeed;
            }
            if (coreSeed != null && !budgetCore)
            {
                BudgetDetailReader.ReadExpense(coreSeed, companyId, year, false, expenseProjects, false);
                if (actualReady)
                    BudgetDetailReader.ReadExpense(coreSeed, companyId, year, true, expenseProjects, signedGc);
                return coreSeed;
            }
            if (coreSeed != null)
            {
                coreSeed.ActualReady = true;
                BudgetDetailReader.ReadTonaj(coreSeed, companyId, year, true);
                BudgetDetailReader.ReadKur(coreSeed, companyId, year, true);
                BudgetDetailReader.ReadIncome(coreSeed, companyId, year, true, 0, signedGc);
                StoreCore(companyId, year, true, coreSeed, stamp, signedGc);
                BudgetDetailReader.ReadExpense(coreSeed, companyId, year, false, expenseProjects, false);
                if (actualReady)
                    BudgetDetailReader.ReadExpense(coreSeed, companyId, year, true, expenseProjects, signedGc);
                return coreSeed;
            }
            Book created = new Book { Year = year, ActualReady = actualReady };
            BudgetDetailReader.ReadCards(created, companyId);
            BudgetDetailReader.ReadTonaj(created, companyId, year, false);
            BudgetDetailReader.ReadKur(created, companyId, year, false);
            BudgetDetailReader.ReadIncome(created, companyId, year, false);
            if (actualReady)
            {
                BudgetDetailReader.ReadTonaj(created, companyId, year, true);
                BudgetDetailReader.ReadKur(created, companyId, year, true);
                BudgetDetailReader.ReadIncome(created, companyId, year, true, 0, signedGc);
            }
            StoreCore(companyId, year, actualReady, created, stamp, signedGc);
            BudgetDetailReader.ReadExpense(created, companyId, year, false, expenseProjects, false);
            if (actualReady)
                BudgetDetailReader.ReadExpense(created, companyId, year, true, expenseProjects, signedGc);
            return created;
        }

        static void ReadActual(Book book, int companyId, int year, IReadOnlyCollection<string> expenseProjects, bool signedGc)
        {
            BudgetDetailReader.ReadTonaj(book, companyId, year, true);
            BudgetDetailReader.ReadKur(book, companyId, year, true);
            BudgetDetailReader.ReadIncome(book, companyId, year, true, 0, signedGc);
            BudgetDetailReader.ReadExpense(book, companyId, year, true, expenseProjects, signedGc);
        }

        static Book FindBook(int companyId, int year, bool actualReady, string projects, bool signedGc)
        {
            for (int i = 0; i < HeldBooks.Count; i++)
            {
                HeldBook held = HeldBooks[i];
                if (held.CompanyId != companyId || held.Year != year || held.ActualReady != actualReady || held.Projects != projects)
                    continue;
                if (i < HeldBooks.Count - 1)
                {
                    HeldBooks.RemoveAt(i);
                    HeldBooks.Add(held);
                }
                return held.Book;
            }
            return null;
        }

        static void Hold(int companyId, int year, bool actualReady, string projects, bool signedGc, Book book)
        {
            if (FindBook(companyId, year, actualReady, projects, signedGc) != null)
                return;
            HeldBooks.Add(new HeldBook
            {
                CompanyId = companyId,
                Year = year,
                ActualReady = actualReady,
                SignedGc = signedGc,
                Projects = projects,
                Book = book
            });
            while (HeldBooks.Count > BookCap)
            {
                int index = 0;
                while (index < HeldBooks.Count && (HeldBooks[index].Book == book || HeldBooks[index].Projects == "*"))
                    index++;
                if (index >= HeldBooks.Count)
                    break;
                HeldBooks.RemoveAt(index);
            }
        }

        /// <summary>
        /// Proje sekmesi, şirket kitabındaki giderden kurulur. Yemekhane şirketin dışında okunduğu için sorguya kalır.
        /// </summary>
        static Book TrySlice(int companyId, int year, bool actualReady, IReadOnlyCollection<string> expenseProjects, string projects)
        {
            if (projects == "*" || expenseProjects == null || AsksCanteen(expenseProjects))
                return null;
            Book company = FindBook(companyId, year, actualReady, "*", false);
            if (company == null || !company.ProjectsKnown)
                return null;
            return Slice(company, expenseProjects);
        }

        static bool AsksCanteen(IReadOnlyCollection<string> projects)
        {
            foreach (string project in projects)
            {
                if (string.Equals((project ?? "").Trim(), BudgetManagementConsts.CanteenProjectCode, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        static Book Slice(Book company, IReadOnlyCollection<string> projects)
        {
            Book copy = CopyBook(company, false);
            foreach (string project in projects)
            {
                string code = (project ?? "").Trim();
                List<Fact> rows;
                if (code.Length == 0 || !company.ExpenseByProject.TryGetValue(code, out rows))
                    continue;
                foreach (Fact fact in rows)
                {
                    Fact target = BudgetDetailReader.FindFact(copy.Expense, fact.Group, fact.GroupName, fact.Account, fact.AccountName, fact.Cost, fact.CostName);
                    if (fact.Order > 0 && fact.Order < target.Order)
                        target.Order = fact.Order;
                    for (int month = 1; month <= 12; month++)
                    {
                        target.Budget[month] += fact.Budget[month];
                        target.Actual[month] += fact.Actual[month];
                    }
                }
            }
            return copy;
        }

        static Book FindCore(int companyId, int year, bool actualReady, bool signed)
        {
            foreach (CompanyCore core in HeldCores)
            {
                if (core.CompanyId == companyId && core.Year == year && core.ActualReady == actualReady)
                    return core.Core;
            }
            return null;
        }

        static void StoreCore(int companyId, int year, bool actualReady, Book source, int stamp, bool signed)
        {
            Book copy = CopyBook(source);
            copy.Expense = new List<Fact>();
            copy.ExpenseByProject = new Dictionary<string, List<Fact>>(StringComparer.OrdinalIgnoreCase);
            copy.ProjectsKnown = false;
            copy.ProjectCodes.Clear();
            lock (BookGate)
            {
                if (stamp != BookStamp || FindCore(companyId, year, actualReady, signed) != null)
                    return;
                HeldCores.Add(new CompanyCore
                {
                    CompanyId = companyId,
                    Year = year,
                    ActualReady = actualReady,
                    Signed = actualReady && signed,
                    Core = copy
                });
                while (HeldCores.Count > CoreCap)
                    HeldCores.RemoveAt(0);
            }
        }

        static string ProjectKey(IReadOnlyCollection<string> projects)
        {
            if (projects == null)
                return "*";
            List<string> codes = new List<string>();
            foreach (string project in projects)
            {
                string code = (project ?? "").Trim();
                if (code.Length > 0)
                    codes.Add(code);
            }
            codes.Sort(StringComparer.OrdinalIgnoreCase);
            return codes.Count == 0 ? "-" : string.Join("|", codes);
        }

        static Book CopyBook(Book source)
        {
            return CopyBook(source, true);
        }

        static Book CopyBook(Book source, bool expense)
        {
            Book copy = new Book { Year = source.Year, ActualReady = source.ActualReady };
            copy.TonajBudget = (decimal[])source.TonajBudget.Clone();
            copy.TonajActual = (decimal[])source.TonajActual.Clone();
            copy.KurBudget = (decimal[])source.KurBudget.Clone();
            copy.KurActual = (decimal[])source.KurActual.Clone();
            foreach (Card card in source.Cards)
            {
                copy.Cards.Add(new Card
                {
                    Code = card.Code,
                    Name = card.Name,
                    ExpenseOrder = card.ExpenseOrder
                });
            }
            copy.Income = CopyFacts(source.Income);
            copy.Contra = CopyFacts(source.Contra);
            copy.GdBudget = CopyBags(source.GdBudget);
            copy.GdActual = CopyBags(source.GdActual);
            foreach (KeyValuePair<string, string> pair in source.GdName)
                copy.GdName[pair.Key] = pair.Value;
            if (!expense)
                return copy;
            copy.Expense = CopyFacts(source.Expense);
            copy.ProjectsKnown = source.ProjectsKnown;
            copy.ProjectCodes.AddRange(source.ProjectCodes);
            foreach (KeyValuePair<string, List<Fact>> pair in source.ExpenseByProject)
                copy.ExpenseByProject[pair.Key] = CopyFacts(pair.Value);
            return copy;
        }

        static List<Fact> CopyFacts(List<Fact> source)
        {
            List<Fact> copy = new List<Fact>();
            foreach (Fact fact in source)
            {
                copy.Add(new Fact
                {
                    Group = fact.Group,
                    GroupName = fact.GroupName,
                    Account = fact.Account,
                    AccountName = fact.AccountName,
                    Cost = fact.Cost,
                    CostName = fact.CostName,
                    Order = fact.Order,
                    Budget = (decimal[])fact.Budget.Clone(),
                    Actual = (decimal[])fact.Actual.Clone()
                });
            }
            return copy;
        }

        static Dictionary<string, decimal[]> CopyBags(Dictionary<string, decimal[]> source)
        {
            Dictionary<string, decimal[]> copy = new Dictionary<string, decimal[]>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, decimal[]> pair in source)
                copy[pair.Key] = (decimal[])pair.Value.Clone();
            return copy;
        }
    }
}
