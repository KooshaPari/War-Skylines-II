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
            string memo,
            long tick)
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
