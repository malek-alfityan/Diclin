namespace Diclin.Domain.Enums;

// All enums are stored in the database as text (e.g. "Male", not 1)
// via Data/ClinicDbContext.cs → ConfigureConventions.

/// <summary>
/// Role of a User account; decides which portal (Area) and permissions apply.
/// Used by: Authentication and authorization.
/// Used for: User.Role.
/// </summary>
public enum UserRole
{
    Admin,
    Dentist,
    Secretary,
    Patient
}

/// <summary>
/// Patient gender.
/// Used by: Secretary (patient form).
/// Used for: Patient.Gender.
/// </summary>
public enum Gender
{
    Male,
    Female
}

/// <summary>
/// Lifecycle of an appointment (spec sections 2 and 9).
/// Used by: Patient, Secretary, Dentist.
/// Used for: Appointment.Status, filters and dashboards.
/// </summary>
public enum AppointmentStatus
{
    Pending,
    Approved,
    Rejected,
    Cancelled,
    Completed
}

/// <summary>
/// Progress of a treatment plan (spec section 6).
/// Used by: Dentist.
/// Used for: TreatmentPlan.Status.
/// </summary>
public enum TreatmentPlanStatus
{
    Planned,
    InProgress,
    Completed,
    Cancelled
}

/// <summary>
/// Payment state of a patient invoice (spec section 8).
/// Used by: Secretary (records payments).
/// Used for: PatientInvoice.PaymentStatus.
/// </summary>
public enum PaymentStatus
{
    Unpaid,
    PartiallyPaid,
    Paid
}

/// <summary>
/// How a patient activated their turn in the queue.
/// Used by: Patient (ArrivedButton, QrCode), Secretary (Reception).
/// Used for: QueueTicket.CheckInMethod; shows reception how each patient checked in.
/// </summary>
public enum CheckInMethod
{
    /// <summary>Patient pressed "I've arrived" in their account (allowed only near the appointment time).</summary>
    ArrivedButton,
    /// <summary>Patient scanned the daily QR code at reception (proves presence in the clinic).</summary>
    QrCode,
    /// <summary>Secretary checked the patient in (no phone, elderly, walk-in).</summary>
    Reception
}

/// <summary>
/// State of a treatment room (spec section 13).
/// Used by: Secretary, Dentist; shown to patients.
/// Used for: DentalRoom.Status.
/// </summary>
public enum RoomStatus
{
    Available,
    Occupied,
    Sterilizing
}

/// <summary>
/// State of a queue ticket (spec section 11).
/// Used by: Secretary, Dentist; shown to patients.
/// Used for: QueueTicket.Status and the waiting screen.
/// </summary>
public enum QueueTicketStatus
{
    /// <summary>Patient pressed "I've arrived"; waits for the secretary to confirm they are really at the clinic.</summary>
    PendingConfirmation,
    Waiting,
    Called,
    InService,
    Done,
    /// <summary>Not used by the current workflow (a called patient who does not answer goes back to Waiting or Left).</summary>
    NoShow,
    /// <summary>Left the queue: apologised, arrival rejected by the secretary, or removed. Reason in LeftReason.</summary>
    Left
}

/// <summary>
/// Why a notification was sent (spec section 10).
/// Used by: System and Secretary.
/// Used for: Notification.Type.
/// </summary>
public enum NotificationType
{
    Reminder24Hours,
    Reminder1Hour,
    AppointmentApproved,
    AppointmentRejected,
    /// <summary>Secretary's "dentist is running late" message to waiting and later patients.</summary>
    QueueDelay,
    /// <summary>"Time for your check-up" message the secretary sends to patients with no visit for 6 months.</summary>
    CheckupRecall,
    /// <summary>Manual message written by the secretary.</summary>
    General
}

/// <summary>
/// Whether a dentist still has to review an invoice.
/// Used by: BillingService, TreatmentService.
/// Used for: PatientInvoice.ReviewStatus. Visit invoices need no review (the dentist wrote them);
/// invoices typed by the reception wait for the dentist's review.
/// </summary>
public enum InvoiceReviewStatus
{
    NotRequired,
    PendingReview,
    Reviewed
}

/// <summary>
/// How a notification is delivered.
/// Used by: System.
/// Used for: Notification.Channel: Sms (to NotificationPhoneNumber) or InApp.
/// </summary>
public enum NotificationChannel
{
    Sms,
    InApp
}

/// <summary>
/// Delivery state of a notification.
/// Used by: System.
/// Used for: Notification.Status: Scheduled → Sent / Failed.
/// </summary>
public enum NotificationStatus
{
    Scheduled,
    Sent,
    /// <summary>Gave up after the last retry (reason in Notification.LastError).</summary>
    Failed,
    /// <summary>Stopped before sending: cancelled by the secretary, or too late (the appointment already started).</summary>
    Cancelled
}

/// <summary>
/// Lifecycle of a material purchase order (spec section 15).
/// Used by: Secretary and Admin.
/// Used for: PurchaseOrder.Status.
/// </summary>
public enum PurchaseOrderStatus
{
    Draft,
    Submitted,
    Ordered,
    /// <summary>Some lines (or part of a line) arrived; the rest is still expected.</summary>
    PartiallyReceived,
    /// <summary>Closed: everything arrived, or the rest was marked as not available.</summary>
    Received,
    Cancelled
}

/// <summary>
/// How a delivery is received (radio button / dropdown in the receive screen).
/// Used by: PurchaseOrderService.ReceiveAsync.
/// </summary>
public enum PurchaseReceiveMode
{
    /// <summary>Everything still expected arrived.</summary>
    Full,
    /// <summary>Only the quantities typed per line arrived (0 = not available this time).</summary>
    Partial
}

/// <summary>
/// How a patient paid.
/// Used by: Secretary (record payment form).
/// Used for: PatientPayment.PaymentMethod and payment reports.
/// </summary>
public enum PaymentMethod
{
    Cash,
    Card,
    BankTransfer
}

/// <summary>
/// Why an inventory quantity changed.
/// Used by: Inventory service (Secretary, Admin).
/// Used for: StockMovement.MovementType and the stock history page.
/// </summary>
public enum StockMovementType
{
    /// <summary>Added when a purchase order is received.</summary>
    PurchaseReceived,
    /// <summary>Materials used in treatments.</summary>
    Usage,
    /// <summary>Manual correction after a stock count (positive or negative).</summary>
    Adjustment,
    /// <summary>Damaged or expired materials thrown away.</summary>
    Damaged
}
