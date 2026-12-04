namespace Sunmeat.Synapse;

/// <summary>Thread-safe, process-local USD admission ledger. It is not a provider billing limit.</summary>
public sealed class UsdBudget
{
    private readonly object gate = new();
    private decimal spent;
    private decimal reserved;

    /// <summary>Creates a shared budget, with no automatic reset.</summary>
    public UsdBudget(decimal limit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        Limit = limit;
    }

    /// <summary>Application-defined USD limit.</summary>
    public decimal Limit { get; }

    /// <summary>Returns spent and reserved amounts atomically.</summary>
    public (decimal Spent, decimal Reserved) Snapshot
    {
        get { lock (gate) { return (spent, reserved); } }
    }

    internal Reservation Admit(decimal? amount)
    {
        lock (gate)
        {
            if (amount is null or <= 0 || amount > Limit - spent - reserved)
            {
                throw new SynapseException(FailureKind.BudgetDenied, "A positive reservation within the available budget is required.");
            }

            reserved += amount.Value;
            return new Reservation(this, amount.Value);
        }
    }

    internal sealed class Reservation(UsdBudget owner, decimal amount) : IDisposable
    {
        private bool completed;

        public void Complete(decimal? actual)
        {
            lock (owner.gate)
            {
                if (completed)
                {
                    return;
                }

                owner.reserved -= amount;
                owner.spent += actual ?? amount;
                completed = true;
            }
        }

        public void Dispose() => Complete(null);
    }
}
