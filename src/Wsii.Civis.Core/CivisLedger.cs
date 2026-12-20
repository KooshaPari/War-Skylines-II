using System;
using System.Collections.Generic;

namespace Wsii.Civis.Core
{
    public sealed class LedgerException : InvalidOperationException
    {
        public LedgerException(string message) : base(message)
        {
        }
    }

    public readonly struct Posting
    {
        public readonly string OwnerId;
        public readonly string DebitAccount;
        public readonly string CreditAccount;
        public readonly long AmountMinor;
        public readonly string Memo;
        public readonly long Tick;

        public Posting(
            string ownerId,
            string debitAccount,
            string creditAccount,
            long amountMinor,
            string memo = "",
            long tick = 0)
        {
            OwnerId = ownerId;
            DebitAccount = debitAccount;
            CreditAccount = creditAccount;
            AmountMinor = amountMinor;
            Memo = memo ?? string.Empty;
            Tick = tick;
        }
    }

    /// <summary>
    /// Integer double-entry ledger ported from p1r/p1r/ledger.py.
    /// Zero floats; enforces per-owner zero-sum and non-negative asset/escrow balances.
    /// </summary>
    public sealed class CivisLedger
    {
        private static readonly HashSet<string> AssetAccounts = new HashSet<string>(StringComparer.Ordinal)
        {
            "cash",
            "inventory",
            "equipment",
            "work_in_progress",
            "receivable",
            "fund/operating",
            "fund/capital",
            "fund/emergency",
            "escrow/health"
        };

        private static readonly HashSet<string> AllAccounts = new HashSet<string>(StringComparer.Ordinal)
        {
            "cash",
            "inventory",
            "equipment",
            "work_in_progress",
            "receivable",
            "fund/operating",
            "fund/capital",
            "fund/emergency",
            "escrow/health",
            "opening_equity",
            "payable",
            "escrow",
            "revenue",
            "expense",
            "equity"
        };

        private readonly SortedDictionary<string, SortedDictionary<string, long>> _balances =
            new SortedDictionary<string, SortedDictionary<string, long>>(StringComparer.Ordinal);

        private readonly List<Posting> _postings = new List<Posting>();

        public IReadOnlyList<Posting> Postings => _postings;

        public static bool IsKnownAccount(string account)
        {
            return !string.IsNullOrEmpty(account) && AllAccounts.Contains(account);
        }

        public static bool IsAssetAccount(string account)
        {
            return !string.IsNullOrEmpty(account) && AssetAccounts.Contains(account);
        }

        public void Post(
            string ownerId,
            string debitAccount,
            string creditAccount,
            long amountMinor,
            string memo,
            long tick)
        {
            if (string.IsNullOrWhiteSpace(ownerId))
            {
                throw new LedgerException("OwnerId must be non-empty.");
            }

            if (!IsKnownAccount(debitAccount))
            {
                throw new LedgerException("Unknown debit account: " + (debitAccount ?? "<null>"));
            }

            if (!IsKnownAccount(creditAccount))
            {
                throw new LedgerException("Unknown credit account: " + (creditAccount ?? "<null>"));
            }

            if (string.Equals(debitAccount, creditAccount, StringComparison.Ordinal))
            {
                throw new LedgerException("Debit and credit accounts must differ: " + debitAccount);
            }

            if (amountMinor <= 0)
            {
                throw new LedgerException("Posting amountMinor must be positive: " + amountMinor);
            }

            if (tick < 0)
            {
                throw new LedgerException("Posting tick must be non-negative: " + tick);
            }

            SortedDictionary<string, long> ownerAccounts;
            if (!_balances.TryGetValue(ownerId, out ownerAccounts))
            {
                ownerAccounts = new SortedDictionary<string, long>(StringComparer.Ordinal);
                _balances[ownerId] = ownerAccounts;
            }

            long curDebit = ownerAccounts.TryGetValue(debitAccount, out long dVal) ? dVal : 0L;
            long curCredit = ownerAccounts.TryGetValue(creditAccount, out long cVal) ? cVal : 0L;

            long nextDebit = checked(curDebit + amountMinor);
            long nextCredit = checked(curCredit - amountMinor);

            if (IsAssetAccount(creditAccount) && nextCredit < 0)
            {
                throw new LedgerException(
                    "Asset account '" + creditAccount + "' for owner '" + ownerId + "' would become negative (" + nextCredit + ").");
            }

            ownerAccounts[debitAccount] = nextDebit;
            ownerAccounts[creditAccount] = nextCredit;
            _postings.Add(new Posting(ownerId, debitAccount, creditAccount, amountMinor, memo, tick));
        }

        /// <summary>
        /// p1r-style posting. Uses the same strict validation as Post(long amount).
        /// </summary>
        public void Post(Posting posting)
        {
            Post(posting.OwnerId, posting.DebitAccount, posting.CreditAccount,
                posting.AmountMinor, posting.Memo, posting.Tick);
        }

        /// <summary>
        /// Mirrors p1r Ledger.post_many: validates and applies each posting sequentially;
        /// a zero amount is a no-op and a bad entry does not roll back earlier entries.
        /// Callers requiring atomicity must pre-validate or use an outer transaction.
        /// </summary>
        public void PostMany(IEnumerable<Posting> postings)
        {
            if (postings == null)
            {
                throw new LedgerException("Posting sequence must not be null.");
            }

            foreach (Posting posting in postings)
            {
                if (posting.AmountMinor < 0)
                {
                    throw new LedgerException("negative posting amount for " + posting.OwnerId);
                }

                if (!IsKnownAccount(posting.DebitAccount))
                {
                    throw new LedgerException("unknown account " + (posting.DebitAccount ?? "<null>"));
                }

                if (!IsKnownAccount(posting.CreditAccount))
                {
                    throw new LedgerException("unknown account " + (posting.CreditAccount ?? "<null>"));
                }

                if (posting.AmountMinor == 0)
                {
                    continue;
                }

                Apply(posting.OwnerId, posting.DebitAccount, posting.AmountMinor);
                Apply(posting.OwnerId, posting.CreditAccount, -posting.AmountMinor);
                _postings.Add(posting);
            }
        }

        private void Apply(string ownerId, string account, long delta)
        {
            if (!_balances.TryGetValue(ownerId, out var ownerAccounts))
            {
                ownerAccounts = new SortedDictionary<string, long>(StringComparer.Ordinal);
                _balances[ownerId] = ownerAccounts;
            }

            long next = checked((ownerAccounts.TryGetValue(account, out long value) ? value : 0L) + delta);
            ownerAccounts[account] = next;
            if (IsAssetAccount(account) && next < 0)
            {
                throw new LedgerException(
                    "asset account " + ownerId + "." + account + " would go negative (" + next + ")");
            }
        }

        /// <summary>
        /// p1r check_balanced: returns problems, empty when every owner nets to zero.
        /// </summary>
        public List<string> CheckBalanced()
        {
            var problems = new List<string>();
            var owners = new SortedSet<string>(_balances.Keys, StringComparer.Ordinal);
            foreach (string owner in owners)
            {
                long total = OwnerTotal(owner);
                if (total != 0L)
                {
                    problems.Add(owner + ": accounts net to " + total + ", expected 0");
                }
            }

            return problems;
        }

        /// <summary>
        /// p1r snapshot: a detached copy keyed by owner and account.
        /// </summary>
        public Dictionary<string, Dictionary<string, long>> Snapshot()
        {
            var result = new Dictionary<string, Dictionary<string, long>>(StringComparer.Ordinal);
            foreach (var owner in _balances)
            {
                var copy = new Dictionary<string, long>(StringComparer.Ordinal);
                foreach (var account in owner.Value)
                {
                    copy[account.Key] = account.Value;
                }

                result[owner.Key] = copy;
            }

            return result;
        }

        public long Balance(string ownerId, string account)
        {
            if (string.IsNullOrEmpty(ownerId) || string.IsNullOrEmpty(account))
            {
                return 0L;
            }

            if (_balances.TryGetValue(ownerId, out var ownerAccounts)
                && ownerAccounts.TryGetValue(account, out long val))
            {
                return val;
            }

            return 0L;
        }

        public long OwnerTotal(string ownerId)
        {
            if (string.IsNullOrEmpty(ownerId) || !_balances.TryGetValue(ownerId, out var ownerAccounts))
            {
                return 0L;
            }

            long total = 0L;
            foreach (var kv in ownerAccounts)
            {
                total = checked(total + kv.Value);
            }

            return total;
        }

        public void AssertInvariants()
        {
            foreach (var ownerEntry in _balances)
            {
                long total = 0L;
                foreach (var acctEntry in ownerEntry.Value)
                {
                    total = checked(total + acctEntry.Value);
                    if (IsAssetAccount(acctEntry.Key) && acctEntry.Value < 0)
                    {
                        throw new LedgerException(
                            "Negative asset balance for " + ownerEntry.Key + "/" + acctEntry.Key + ": " + acctEntry.Value);
                    }
                }

                if (total != 0L)
                {
                    throw new LedgerException(
                        "Zero-sum ledger violation for owner '" + ownerEntry.Key + "': sum=" + total);
                }

                long escrow = Balance(ownerEntry.Key, "escrow");
                if (escrow < 0)
                {
                    throw new LedgerException(
                        "Negative escrow balance for owner '" + ownerEntry.Key + "': " + escrow);
                }
            }
        }

        public void Clear()
        {
            _balances.Clear();
            _postings.Clear();
        }

        public IEnumerable<string> Owners => _balances.Keys;

        public IEnumerable<KeyValuePair<string, long>> GetOwnerAccounts(string ownerId)
        {
            if (_balances.TryGetValue(ownerId, out var ownerAccounts))
            {
                return ownerAccounts;
            }

            return Array.Empty<KeyValuePair<string, long>>();
        }
    }
}
