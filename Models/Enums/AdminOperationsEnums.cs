namespace AUBDigitalAcademy.Models.Enums;

public enum ScheduleSessionType
{
    Lecture = 0,
    Lab = 1,
    Exam = 2,
    Review = 3
}

public enum InvoiceStatus
{
    Draft = 0,
    Issued = 1,
    PartiallyPaid = 2,
    Paid = 3,
    Overdue = 4,
    Cancelled = 5
}

public enum PaymentMethod
{
    BankTransfer = 0,
    Cash = 1,
    Card = 2,
    ABA = 3,
    Wing = 4
}

public enum PaymentStatus
{
    Completed = 0,
    Pending = 1,
    Refunded = 2,
    Failed = 3
}

public enum PayrollStatus
{
    Pending = 0,
    Approved = 1,
    Paid = 2,
    Cancelled = 3
}
