namespace Sunmeat.Synapse;

/// <summary>Immutable local admission policy. Synapse 1.0 supports USD only and never converts currencies.</summary>
public sealed record BudgetPolicy
{
    /// <summary>Three-letter currency code; only USD is supported by the in-memory ledger.</summary>
    public string Currency { get; init; } = "USD";

    /// <summary>Maximum estimated cost admitted for one provider submission.</summary>
    public decimal? MaxPerRequest { get; init; }

    /// <summary>Maximum estimated cost admitted per UTC day.</summary>
    public decimal? MaxPerDay { get; init; }

    /// <summary>Maximum estimated cost admitted per UTC calendar month.</summary>
    public decimal? MaxPerMonth { get; init; }

    /// <summary>Reject instead of allowing an operation whose cost cannot be bounded.</summary>
    public bool RejectUnknownCost { get; init; } = true;
}

/// <summary>Fluent builder for a local budget policy.</summary>
public sealed class BudgetBuilder
{
    private string currency = "USD";
    private decimal? perRequest;
    private decimal? perDay;
    private decimal? perMonth;
    private bool rejectUnknown = true;

    /// <summary>Sets the budget currency. Synapse 1.0 accepts USD only.</summary>
    public BudgetBuilder Currency(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        if (!string.Equals(code, "USD", StringComparison.Ordinal))
        {
            throw new NotSupportedException("Synapse 1.0 local budgets support USD only and never apply implicit currency conversion.");
        }

        currency = code;
        return this;
    }

    /// <summary>Sets the per-provider-submission ceiling in USD.</summary>
    public BudgetBuilder MaxPerRequest(decimal amount)
    {
        NonNegative(amount, nameof(amount));
        perRequest = amount;
        return this;
    }

    /// <summary>Sets the UTC daily ceiling in USD.</summary>
    public BudgetBuilder MaxPerDay(decimal amount)
    {
        NonNegative(amount, nameof(amount));
        perDay = amount;
        return this;
    }

    /// <summary>Sets the UTC monthly ceiling in USD.</summary>
    public BudgetBuilder MaxPerMonth(decimal amount)
    {
        NonNegative(amount, nameof(amount));
        perMonth = amount;
        return this;
    }

    /// <summary>Controls whether unknown prices, usage, or output bounds fail admission. The safe default is true.</summary>
    public BudgetBuilder RejectUnknownCost(bool reject = true)
    {
        rejectUnknown = reject;
        return this;
    }

    internal BudgetPolicy Build()
    {
        if (perRequest is null && perDay is null && perMonth is null && rejectUnknown)
        {
            // A policy with no ceilings still admits known-cost requests and rejects unknown ones.
            return new BudgetPolicy { Currency = currency, RejectUnknownCost = rejectUnknown };
        }

        return new BudgetPolicy
        {
            Currency = currency,
            MaxPerRequest = perRequest,
            MaxPerDay = perDay,
            MaxPerMonth = perMonth,
            RejectUnknownCost = rejectUnknown
        };
    }

    private static void NonNegative(decimal amount, string name)
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(name, "Budget amounts cannot be negative.");
        }
    }
}

/// <summary>Point-in-time local ledger state. It is not a provider invoice.</summary>
public sealed record BudgetSnapshot(
    bool Configured,
    string Currency,
    decimal SpentToday,
    decimal ReservedToday,
    decimal SpentThisMonth,
    decimal ReservedThisMonth,
    decimal? MaxPerRequest,
    decimal? MaxPerDay,
    decimal? MaxPerMonth,
    int ActiveReservations,
    DateTimeOffset CapturedAtUtc);

/// <summary>
/// Exposes local usage accounting and explicit administrative reset. The ledger is process-local and resets on restart.
/// </summary>
public sealed class SynapseUsageTracker
{
    private readonly BudgetLedger? ledger;

    internal SynapseUsageTracker(BudgetLedger? ledger) => this.ledger = ledger;

    /// <summary>Returns spent, resolved reservations, and active reservations atomically.</summary>
    public BudgetSnapshot GetSnapshot() => ledger?.Snapshot() ??
        new BudgetSnapshot(false, "USD", 0m, 0m, 0m, 0m, null, null, null, 0, DateTimeOffset.UtcNow);

    /// <summary>
    /// Clears local spent counters for the current UTC day and month. Active reservations must be resolved first.
    /// </summary>
    public BudgetSnapshot Reset(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (ledger is null)
        {
            return GetSnapshot();
        }

        return ledger.Reset(reason);
    }
}

internal sealed class BudgetLedger
{
    private readonly object gate = new();
    private readonly BudgetPolicy policy;
    private readonly TimeProvider timeProvider;
    private DateOnly day;
    private DateOnly month;
    private decimal spentToday;
    private decimal reservedToday;
    private decimal spentMonth;
    private decimal reservedMonth;
    private int activeReservations;

    public BudgetLedger(BudgetPolicy policy, TimeProvider timeProvider)
    {
        if (!string.Equals(policy.Currency, "USD", StringComparison.Ordinal))
        {
            throw new NotSupportedException("Synapse 1.0 local budgets support USD only.");
        }

        this.policy = policy;
        this.timeProvider = timeProvider;
        Rollover();
    }

    public BudgetPolicy Policy => policy;

    public Reservation Reserve(decimal amount, decimal operationRemaining)
    {
        if (amount <= 0)
        {
            throw new SynapseException(FailureKind.BudgetExceeded, "A positive cost reservation is required.");
        }

        lock (gate)
        {
            Rollover();
            if (policy.MaxPerRequest is { } request && amount > request)
            {
                throw new SynapseException(FailureKind.BudgetExceeded, "The reservation exceeds the per-request budget.");
            }

            if (operationRemaining < 0 || amount > operationRemaining)
            {
                throw new SynapseException(FailureKind.BudgetExceeded, "The reservation exceeds the remaining per-operation budget.");
            }

            if (policy.MaxPerDay is { } daily && spentToday + reservedToday + amount > daily)
            {
                throw new SynapseException(FailureKind.BudgetExceeded, "The reservation exceeds the UTC daily budget.");
            }

            if (policy.MaxPerMonth is { } monthly && spentMonth + reservedMonth + amount > monthly)
            {
                throw new SynapseException(FailureKind.BudgetExceeded, "The reservation exceeds the UTC monthly budget.");
            }

            reservedToday += amount;
            reservedMonth += amount;
            activeReservations++;
            return new Reservation(this, amount);
        }
    }

    public BudgetSnapshot Snapshot()
    {
        lock (gate)
        {
            Rollover();
            return new BudgetSnapshot(true, policy.Currency, spentToday, reservedToday, spentMonth, reservedMonth,
                policy.MaxPerRequest, policy.MaxPerDay, policy.MaxPerMonth, activeReservations, timeProvider.GetUtcNow());
        }
    }

    public BudgetSnapshot Reset(string reason)
    {
        lock (gate)
        {
            Rollover();
            if (activeReservations > 0)
            {
                throw new InvalidOperationException("Resolve active budget reservations before resetting the local ledger.");
            }

            spentToday = 0;
            spentMonth = 0;
            reservedToday = 0;
            reservedMonth = 0;
            Diagnostics.Source.StartActivity("budget.reset")?.SetTag("synapse.reset.reason", reason);
            return SnapshotUnsafe();
        }
    }

    private BudgetSnapshot SnapshotUnsafe() => new(true, policy.Currency, spentToday, reservedToday, spentMonth,
        reservedMonth, policy.MaxPerRequest, policy.MaxPerDay, policy.MaxPerMonth, activeReservations, timeProvider.GetUtcNow());

    private void Rollover()
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(now);
        var currentMonth = new DateOnly(now.Year, now.Month, 1);
        if (today != day)
        {
            day = today;
            spentToday = 0;
            reservedToday = 0;
        }

        if (currentMonth != month)
        {
            month = currentMonth;
            spentMonth = 0;
            reservedMonth = 0;
        }
    }

    private void Complete(Reservation reservation, bool hasActual, decimal actual)
    {
        lock (gate)
        {
            if (reservation.Resolved)
            {
                return;
            }

            Rollover();
            reservedToday -= reservation.Amount;
            reservedMonth -= reservation.Amount;
            activeReservations--;
            var charge = hasActual && actual >= 0 ? actual : reservation.Amount;
            spentToday += charge;
            spentMonth += charge;
            reservation.ChargedAmount = charge;
            reservation.ChargedConservatively = !hasActual || actual < 0;
            reservation.Resolved = true;
        }
    }

    internal sealed class Reservation : IDisposable
    {
        private readonly BudgetLedger ledger;

        public Reservation(BudgetLedger ledger, decimal amount)
        {
            this.ledger = ledger;
            Amount = amount;
        }

        public decimal Amount { get; }

        /// <summary>The amount actually charged after reconciliation or conservative unresolved charging.</summary>
        public decimal ChargedAmount { get; internal set; }

        /// <summary>True when the full reservation was charged because actual cost was unavailable.</summary>
        public bool ChargedConservatively { get; internal set; }

        public bool Resolved { get; internal set; }

        /// <summary>Reconciles with reported usage when both usage and complete pricing were available.</summary>
        public void Complete(decimal? actual) => ledger.Complete(this, actual is not null, actual ?? 0m);

        /// <summary>Releases an unused reservation when no provider submission was made.</summary>
        public void Release()
        {
            lock (ledger.gate)
            {
                if (Resolved)
                {
                    return;
                }

                ledger.Rollover();
                ledger.reservedToday -= Amount;
                ledger.reservedMonth -= Amount;
                ledger.activeReservations--;
                ChargedAmount = 0;
                ChargedConservatively = false;
                Resolved = true;
            }
        }

        /// <summary>Unresolved reservations are conservatively charged rather than silently released.</summary>
        public void Dispose() => ledger.Complete(this, false, 0m);
    }
}
