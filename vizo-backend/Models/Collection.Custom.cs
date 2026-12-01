using System.ComponentModel.DataAnnotations.Schema;

namespace vizo_backend.Models;

public partial class Collection
{
    /// <summary>
    /// The Cash &amp; Bank account the money was received into, picked from the
    /// chart on the Collect modal (database/43_collection_deposit_account.sql).
    /// NULL on older collections, which post through their method instead --
    /// see LedgerPosting.PostCollectionAsync. A plain column, not a navigation,
    /// so the scaffolded Collection.cs and Account.cs stay untouched.
    /// </summary>
    public int? DepositAccountId { get; set; }

    /// <summary>
    /// When the rep who holds this money was last reminded to hand it in
    /// (database/46_collection_reminders.sql). Stamped when the rep files it,
    /// then by CollectionReminderService while it stays AWAITING.
    ///
    /// The column type is spelled out: left to convention, EF maps a DateTime
    /// to "timestamp with time zone", Npgsql then refuses the Pakistan-time
    /// (Kind=Unspecified) value, and every rep's collection failed to save
    /// (the owner, 1 Dec).
    /// </summary>
    [Column(TypeName = "timestamp without time zone")]
    public DateTime? RemindedAt { get; set; }
}
