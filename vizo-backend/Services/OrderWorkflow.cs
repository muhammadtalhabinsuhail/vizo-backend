namespace vizo_backend.Services;

/// <summary>
/// The order lifecycle, and who is allowed to move it.
///
/// ─────────────────────────── THE CHAIN ─────────────────────────────────────
///
///   1  DRAFT                    sales writes it
///   2  SUBMITTED                sales sends it in           -> admin must decide
///   3  CONFIRMED                admin says yes              (or DECLINED)
///   4  INVOICED                 accounts bills it           ("Invoiced/Edit")
///   5  AT_ORDER_DEPT            order dept is working on it ("Processing in
///                               Order Dept")
///   6  DISPATCHED               it leaves -- AND THE STOCK LEAVES WITH IT
///   7  DELIVERED                sales confirms it arrived
///
/// SEVEN STEPS, NOT TEN. "Seen by Warehouse", "On way to Order Dept" and
/// "Packaging" were removed on 22 September at the owner's instruction: three
/// separate presses that said nothing the one before them had not already
/// said, and the orders sitting in them had been there for days.
///
/// THE WAREHOUSE ROLE ITSELF IS GONE (this session). It never moved an order in
/// this chain -- /warehouse was a picking list to read, not a queue to click
/// through -- so removing it changes no rule here. Warehouse LOCATIONS remain:
/// stock still sits at "Karachi Warehouse" and it is still a place a transfer
/// can move goods to or from. What is gone is the job title and its screen.
///
/// DISPATCHED IS WHERE THE STOCK COMES OFF THE SHELF. Nothing in the chain used
/// to move stock at any step (the old /packing screen did, on its own status,
/// off to one side), so everything sold through the chain was still counted as
/// being on a shelf. Now the person dispatching is asked WHICH place it is
/// going out of, and that place is what the goods are taken from -- see
/// SalesController.SetOrderStatus.
///
/// ─────────────────────────── AND WHO MOVES IT ──────────────────────────────
///
/// One rule above all the others: THE SUPER ADMIN CAN SET ANY STATUS, in any
/// direction, at any time. Dispatched back to Submitted is allowed. Since
/// 21 Oct THE ACCOUNTANT MAY MOVE IT ALONG THE CHAIN THE SAME WAY (see
/// MayMoveAnywhere). Everybody else may only make the one move that is theirs,
/// from the step before it.
///
/// This lives in one class rather than being scattered through the controller
/// because the same rules answer three different questions -- may this person
/// make this move, what is the next move for the button, and what should the
/// dropdown offer -- and three copies of a rule is three rules.
/// </summary>
public static class OrderWorkflow
{
    // ── the statuses, as keys ──────────────────────────────────────────────
    public const string Draft        = "DRAFT";
    public const string Submitted    = "SUBMITTED";
    public const string Confirmed    = "CONFIRMED";
    public const string Declined     = "DECLINED";
    public const string Invoiced     = "INVOICED";
    /* The key is unchanged -- every row in "SalesOrder" and every line of
       history points at it. Only the words people read changed: it is
       "Processing in Order Dept" now (migration 21). */
    public const string AtOrderDept  = "AT_ORDER_DEPT";
    public const string Dispatched   = "DISPATCHED";
    public const string Delivered    = "DELIVERED";

    public const string CreditHold   = "CREDIT_HOLD";
    public const string Cancelled    = "CANCELLED";
    public const string Returned     = "RETURNED";

    public const string RoleAdmin     = "super-admin";
    public const string RoleSales     = "sales";
    public const string RoleOrderDept = "order-dept";
    public const string RoleAccountant = "accountant";

    /// <summary>The chain, in order. Step number is index + 1.</summary>
    public static readonly IReadOnlyList<string> Chain = new[]
    {
        Draft, Submitted, Confirmed, Invoiced, AtOrderDept, Dispatched, Delivered
    };

    /// <summary>Where a status sits in the chain, or null if it is off it.</summary>
    public static int? Step(string statusKey)
    {
        var i = Chain.ToList().IndexOf(statusKey);
        return i < 0 ? null : i + 1;
    }

    /// <summary>The status that normally comes next, or null at the end.</summary>
    public static string? NextInChain(string statusKey)
    {
        var i = Chain.ToList().IndexOf(statusKey);
        if (i < 0 || i == Chain.Count - 1) return null;
        return Chain[i + 1];
    }

    /// <summary>
    /// Every move anybody other than the Super Admin is allowed to make.
    ///
    /// Read it as: from THIS status, to THAT status, these roles may do it.
    /// A move not in this table is refused for everyone except the admin.
    /// </summary>
    private static readonly List<(string From, string To, string[] Roles)> Moves = new()
    {
        // Sales writes the order and sends it in.
        (Draft,       Submitted,   new[] { RoleSales, RoleOrderDept }),

        /* THE ADMIN OR THE ACCOUNTANT DECIDES WHETHER IT GOES AHEAD (the
           owner, 30 Sep: "super admin aur accountant ... in dono mein se koi
           bhi confirmed aur invoiced kar sakta hai"). It was the admin alone,
           which left every order waiting on one person while the accountant --
           who bills it one step later anyway -- could only watch. */
        (Submitted,   Confirmed,   new[] { RoleAdmin, RoleAccountant }),
        (Submitted,   Declined,    new[] { RoleAdmin, RoleAccountant }),
        (CreditHold,  Confirmed,   new[] { RoleAccountant }),

        /* TAKING AN ORDER OFF THE CHAIN -- declined, cancelled, or put on hold
           for crossing the customer's limit -- is the accountant's as well as
           the admin's, up to the moment the goods leave. Before that nothing
           physical has happened, so the bill is simply voided and its entry
           taken out of the customer's ledger (SalesController.VoidOrderInvoice).
           After Dispatched the stock is gone and it is a sales return instead,
           which is why DISPATCHED and DELIVERED are not on this list. */
        (Submitted,   CreditHold,  new[] { RoleAccountant }),
        (Submitted,   Cancelled,   new[] { RoleAccountant }),
        (Confirmed,   Declined,    new[] { RoleAccountant }),
        (Confirmed,   Cancelled,   new[] { RoleAccountant }),
        (Confirmed,   CreditHold,  new[] { RoleAccountant }),
        (Invoiced,    Declined,    new[] { RoleAccountant }),
        (Invoiced,    Cancelled,   new[] { RoleAccountant }),
        (Invoiced,    CreditHold,  new[] { RoleAccountant }),
        (AtOrderDept, Declined,    new[] { RoleAccountant }),
        (AtOrderDept, Cancelled,   new[] { RoleAccountant }),
        (AtOrderDept, CreditHold,  new[] { RoleAccountant }),
        (CreditHold,  Declined,    new[] { RoleAccountant }),
        (CreditHold,  Cancelled,   new[] { RoleAccountant }),

        /* BILLING IT IS THE BACK OFFICE'S JOB, NOT THE REP'S.

           It used to be (Confirmed -> Invoiced, sales or admin). The owner took
           that right off sales: "invoiced/Edit ka status done krna ka right
           sales person se lelo ... wo accountant ya super admin krsakta hai".

           The reasoning behind it is the ordinary one for a distributor: the
           person who negotiated the price should not also be the person who
           settles what the customer is billed. The step is called
           "Invoiced/Edit" on screen because at that moment accounts may still
           correct the order -- see MayEditOrder -- and the invoice is cut from
           whatever the order says once they are done with it. */
        (Confirmed,   Invoiced,    new[] { RoleAccountant }),

        /* The order department takes it from the invoice, and there is one
           step in between rather than four. Deliberately NOT from CONFIRMED:
           picking stock against an order the office has not yet billed is how
           goods leave with no invoice behind them. */
        /* ONLY THE ADMIN OR THE ACCOUNTANT RELEASES AN ORDER TO THE FLOOR (the
           owner, 2 Oct): until one of them sets "Processing in Order Dept", the
           order department cannot start packing it. The desk used to be able
           to take it up itself, and to dispatch straight from Invoiced. */
        (Invoiced,    AtOrderDept, new[] { RoleAccountant }),

        /* THE PACKING SCREEN DISPATCHES DIRECTLY FROM INVOICED, SKIPPING THE
           STOP AT AT_ORDER_DEPT.

           Added 23 September for the Packing page: its flow is pick an order,
           adjust quantities, choose a courier, press Dispatch -- there is no
           separate "I am now working on this" click in between, and asking for
           one would just be a screen nobody presses before doing the real
           thing anyway. AtOrderDept still exists and is still a legal stop
           (an order can sit there, and the order detail page's dropdown still
           offers it), but it is no longer the ONLY road to Dispatched. Same
           two roles as the step already below this one, because "who may
           dispatch" was already answered once and should not need answering
           twice for the same order two lines apart. */
        (Invoiced,    Dispatched,  new[] { RoleAccountant }),

        /* SENDING IT OUT. The owner named three roles for this one, because it
           is the step that takes the stock off the shelf and somebody has to be
           able to do it when the order desk is out: "accountant role and order
           department role and super admin role". Whoever presses it is asked
           which place it is going out of. */
        (AtOrderDept, Dispatched,  new[] { RoleOrderDept, RoleAccountant }),

        // Sales confirms the customer actually got it -- they are the one who
        // will hear about it if the customer did not.
        (Dispatched,  Delivered,   new[] { RoleSales }),
    };

    /// <summary>
    /// May this role move an order from one status to another?
    ///
    /// The Super Admin may always. That is the point of the role, and the brief
    /// asks for it in those words: any status, forward or backward.
    /// </summary>
    public static bool CanMove(string roleKey, string from, string to)
    {
        if (roleKey == RoleAdmin) return true;
        if (from == to) return false;

        /* The accountant may now put an order on any step of the chain, from
           any step -- see MayMoveAnywhere. The moves OFF the chain (declined,
           cancelled, held) stay in the table below, so they keep exactly the
           limits they had: nothing here lets the accountant cancel an order
           whose goods have already left. */
        if (MayMoveAnywhere(roleKey) && Chain.Contains(to) && from != Returned) return true;

        return Moves.Any(m => m.From == from && m.To == to && m.Roles.Contains(roleKey));
    }

    /// <summary>
    /// The single move this person can make on an order in this state, if there
    /// is exactly one. Drives the one-click button next to Print Bill.
    ///
    /// For the Super Admin that is the next step in the chain -- they can set
    /// anything, but the button should offer the obvious thing.
    /// </summary>
    public static string? NextFor(string roleKey, string currentStatus)
    {
        if (MayMoveAnywhere(roleKey))
        {
            /* A declined or cancelled order has no natural "next"; the admin
               uses the dropdown to put it wherever they want. */
            if (currentStatus is Declined or Cancelled or Returned) return null;
            return NextInChain(currentStatus);
        }

        var mine = Moves
            .Where(m => m.From == currentStatus && m.Roles.Contains(roleKey))
            /* Declining is never the one-click action. It needs a reason and a
               moment's thought, so it stays a deliberate choice. */
            .Where(m => m.To != Declined)
            .Select(m => m.To)
            .ToList();

        return mine.Count == 1 ? mine[0] : null;
    }

    /// <summary>
    /// Everything this person may set the order to right now.
    ///
    /// The admin gets the whole list, which is what makes the dropdown a
    /// dropdown rather than a single button.
    /// </summary>
    public static IReadOnlyList<string> AllowedTargets(string roleKey, string currentStatus)
    {
        if (roleKey == RoleAdmin)
        {
            return Chain
                .Concat(new[] { Declined, CreditHold, Cancelled })
                .Where(s => s != currentStatus)
                .ToList();
        }

        /* The accountant: every step of the chain, forward or backward, plus
           whichever of declined / cancelled / held the table still gives them
           from here (none, once the goods have left). */
        if (MayMoveAnywhere(roleKey))
        {
            if (currentStatus == Returned) return new List<string>();
            var offChain = Moves
                .Where(m => m.From == currentStatus && m.Roles.Contains(roleKey) && !Chain.Contains(m.To))
                .Select(m => m.To);
            return Chain.Where(s => s != currentStatus).Concat(offChain).Distinct().ToList();
        }

        return Moves
            .Where(m => m.From == currentStatus && m.Roles.Contains(roleKey))
            .Select(m => m.To)
            .Distinct()
            .ToList();
    }

    /// <summary>
    /// A salesperson may only create an order as a draft or submit it. Anything
    /// further is somebody else's decision to make.
    /// </summary>
    /// <summary>
    /// May this role put an order on any step of the chain, forward or
    /// backward?
    ///
    /// The Super Admin always could. The accountant may too since 21 Oct (the
    /// owner: "accountant can update status forward and backward ... as you did
    /// for admin panel") -- they run the orders day to day, and a misclick one
    /// step too far used to need the owner to put it back.
    /// </summary>
    public static bool MayMoveAnywhere(string roleKey) =>
        roleKey is RoleAdmin or RoleAccountant;

    public static bool CanCreateWithStatus(string roleKey, string statusKey) =>
        roleKey == RoleAdmin || statusKey is Draft or Submitted;

    /// <summary>
    /// May this role cut an invoice for an order at all?
    ///
    /// The same rule as the Confirmed -> Invoiced move above, in a form the
    /// other two routes to a bill can ask: POST /orders/{id}/invoice, and the
    /// "raise the invoice too" tick on a new order. All three used to answer
    /// this question differently -- the chain said sales or admin, the endpoint
    /// said anybody holding invoices.create (which the order desk holds), and
    /// the tick said anybody but sales -- so taking the right off the rep in
    /// one place would simply have moved them to another.
    /// </summary>
    public static bool MayInvoice(string roleKey) =>
        roleKey is RoleAdmin or RoleAccountant;

    /// <summary>
    /// May this role send an order out -- and therefore take the stock off a
    /// shelf? The owner's three: the order desk, accounts and the owner.
    ///
    /// Asked by the status endpoint before it moves anything, and by the screen
    /// before it draws the "where is this going out of?" dialog.
    /// </summary>
    public static bool MayDispatch(string roleKey) =>
        roleKey is RoleAdmin or RoleAccountant or RoleOrderDept;

    /// <summary>
    /// May this role change an order's lines and prices as it stands, with no
    /// approved change request behind them?
    ///
    /// The Super Admin always may. Accounts may while the order is theirs to
    /// deal with -- confirmed, or invoiced and not yet picked -- because that
    /// is the half of "Invoiced/Edit" that is not the invoice: a price the
    /// office has to correct before the customer is billed for it -- or while it
    /// is held over the customer's limit, where bringing the order down is one
    /// of the answers (the owner, 19 Dec). Once the
    /// warehouse has the order in hand the goods are moving, so it goes back to
    /// being the owner's decision alone.
    ///
    /// Everybody else asks, and the admin approves one change at a time -- see
    /// OrderChangeRequest.
    /// </summary>
    public static bool MayEditOrder(string roleKey, string statusKey) =>
        roleKey == RoleAdmin ||
        (roleKey == RoleAccountant && statusKey is Confirmed or Invoiced or CreditHold);

    /// <summary>
    /// Which roles hear about an order arriving at this status, and in what
    /// words. Empty audience means nobody needs telling.
    /// </summary>
    public static (string Kind, string[] Roles, string Purpose, string Body) Announcement(
        string statusKey, string orderNo, string customer, string actor)
        => statusKey switch
        {
            /* Both approvers hear about a new order, because either may now
               confirm it (the owner, 30 Sep). */
            Submitted => (NotificationKinds.OrderCreated,
                new[] { RoleAdmin, RoleAccountant },
                $"New order from {actor}",
                $"{orderNo} -- {customer}. Waiting for you to confirm or decline it."),

            Confirmed => (NotificationKinds.OrderConfirmed,
                /* ACCOUNTS IS THE ONE WHO ACTS NEXT. Confirming an order used
                   to tell the warehouse to "prepare the stock", which they
                   cannot do: their first move opens at Invoiced, and the
                   invoice is now the back office's to cut. So the accountant is
                   on this list, and the words say what is actually waited on.
                   The order desk is kept on it as a heads-up -- knowing an order
                   is coming is worth something even when there is nothing to
                   press yet. */
                new[] { RoleAdmin, RoleAccountant, RoleOrderDept, RoleSales },
                $"Order confirmed by {actor}",
                $"{orderNo} -- {customer}. Waiting for accounts to invoice it."),

            Declined => (NotificationKinds.OrderConfirmed,
                new[] { RoleAdmin, RoleSales },
                $"Order declined by {actor}",
                $"{orderNo} -- {customer} was declined."),

            /* The owner asked to be told, and so does the accountant who did it
               (their copy is suppressed by exceptUserId, so this reaches the
               other one). The order desk is here because this is the step
               that puts the order in front of it -- the invoice is cut and the
               stock can be picked. */
            Invoiced => (NotificationKinds.InvoiceRaised,
                new[] { RoleAdmin, RoleAccountant, RoleOrderDept },
                $"Order invoiced by {actor}",
                $"{orderNo} -- {customer} has been invoiced. Set it to Processing in Order Dept to release it for packing."),

            /* "PROCESSING IN ORDER DEPT" IS THE ORDER DESK'S CUE (the owner,
               30 Sep): the admin or the accountant sets it, and the desk must
               be told, because that is what puts the order on its Packing
               screen as "Ready for packing". The rep wants to be able to tell
               the customer; the rep is added by the caller through
               alsoUserIds. */
            AtOrderDept => (NotificationKinds.OrderPacked,
                new[] { RoleAdmin, RoleOrderDept, RoleSales },
                $"Ready for packing -- sent by {actor}",
                $"{orderNo} -- {customer} is ready for packing in the order department."),

            Cancelled => (NotificationKinds.OrderConfirmed,
                new[] { RoleAdmin, RoleAccountant, RoleSales },
                $"Order cancelled by {actor}",
                $"{orderNo} -- {customer} was cancelled."),

            Dispatched => (NotificationKinds.OrderDispatched,
                new[] { RoleAdmin, RoleSales, RoleAccountant },
                $"Order dispatched by {actor}",
                $"{orderNo} -- {customer} has left, and the stock is off the shelf."),

            Delivered => (NotificationKinds.OrderDelivered,
                new[] { RoleAdmin, RoleAccountant },
                $"Order delivered",
                $"{orderNo} reached {customer}."),

            _ => ("", Array.Empty<string>(), "", "")
        };
}
