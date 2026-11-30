-- Loads a LARGE test data set (about 2 years of a busy clinic) to measure the API speed. Local / test databases only.
--   3 dentists, 20,000 patients (2 % archived), 60,000 appointments, 40,000 visits with 40,000 invoices and 60,000 lines,
--   30,000 payments, 50,000 notifications, 300 stock items with 10,000 stock movements.
-- Every row uses test phones 07889xxxxx / 'ZTest ...' names, so tests\e2e\cleanup.sql removes all of it.
-- Set-based inserts (no loops): a few seconds on LocalDB.
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @now datetime2 = SYSUTCDATETIME();
DECLARE @today date = CAST(GETDATE() AS date);
DECLARE @adminId int = (SELECT MIN(Id) FROM Users WHERE Role = 'Admin');

-- n = 1 .. 60,000
IF OBJECT_ID('tempdb..#n') IS NOT NULL DROP TABLE #n;
SELECT TOP (60000) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n INTO #n
FROM sys.all_objects a CROSS JOIN sys.all_objects b;

-- ---------- Dentists ----------
INSERT Users (FirstName, LastName, PhoneNumber, Role, IsActive, CreatedAt)
SELECT CONCAT('PerfDentist', n), 'ZTest', CONCAT('078890000', n), 'Dentist', 1, @now FROM #n WHERE n <= 3;
INSERT Dentists (UserId, AppointmentSlotMinutes, IsHeadDentist)
SELECT Id, 30, 0 FROM Users WHERE PhoneNumber IN ('0788900001', '0788900002', '0788900003');
DECLARE @firstDentist int = (SELECT MIN(d.Id) FROM Dentists d JOIN Users u ON u.Id = d.UserId WHERE u.PhoneNumber LIKE '07889000%');

-- ---------- Patients ----------
INSERT Users (FirstName, LastName, PhoneNumber, Role, IsActive, CreatedAt)
SELECT CHOOSE(n % 10 + 1, 'Ahmad', 'Sara', 'Omar', 'Lina', 'Khaled', 'Rana', 'Yousef', 'Dana', 'Ali', 'Huda'),
       CONCAT('Perf', n), CONCAT('07889', RIGHT(CONCAT('00000', n + 10000), 5)), 'Patient', 1,
       DATEADD(day, -(n % 730), @now)
FROM #n WHERE n <= 20000;
INSERT Patients (UserId, DateOfBirth, Gender, NotificationPhoneNumber, HasCustomNotificationPhone, IsArchived, ArchivedAt, ArchiveReason)
SELECT u.Id, DATEADD(day, -(7000 + u.Id % 15000), @today), CASE u.Id % 2 WHEN 0 THEN 'Male' ELSE 'Female' END, u.PhoneNumber, 0,
       CASE WHEN u.Id % 50 = 0 THEN 1 ELSE 0 END, CASE WHEN u.Id % 50 = 0 THEN @now END, CASE WHEN u.Id % 50 = 0 THEN 'Perf test' END
FROM Users u WHERE u.PhoneNumber LIKE '07889%' AND u.Role = 'Patient';
DECLARE @firstPatient int = (SELECT MIN(p.Id) FROM Patients p JOIN Users u ON u.Id = p.UserId WHERE u.PhoneNumber LIKE '07889%');

-- ---------- Appointments: one year back, one month ahead ----------
INSERT Appointments (PatientId, DentistId, Date, StartTime, EndTime, Status, Reason, CreatedAt)
SELECT @firstPatient + n % 20000, @firstDentist + n % 3,
       DATEADD(day, (n % 396) - 365, @today),
       DATEADD(minute, 30 * (n / 396 % 24), CAST('08:00' AS time)),
       DATEADD(minute, 30 * (n / 396 % 24) + 30, CAST('08:00' AS time)),
       CASE WHEN DATEADD(day, (n % 396) - 365, @today) > @today THEN CASE n % 4 WHEN 0 THEN 'Pending' ELSE 'Approved' END
            ELSE CHOOSE(n % 6 + 1, 'Completed', 'Completed', 'Completed', 'Cancelled', 'Rejected', 'Completed') END,
       'Perf test', @now
FROM #n;

-- ---------- Visits + invoices + lines + payments ----------
INSERT Treatments (PatientId, DentistId, VisitDate, Diagnosis)
SELECT @firstPatient + (n * 7) % 20000, @firstDentist + n % 3, DATEADD(minute, -(n * 26), @now), 'Perf test'
FROM #n WHERE n <= 40000;

INSERT PatientInvoices (InvoiceNumber, PatientId, TreatmentId, DentistId, IssueDate, TotalAmount, PaidAmount, PaymentStatus, PaidAt, ReviewStatus)
SELECT CONCAT('PERF-', t.Id), t.PatientId, t.Id, t.DentistId, t.VisitDate,
       CASE WHEN t.Id % 3 = 0 THEN 70 ELSE 40 END,
       CASE t.Id % 4 WHEN 0 THEN 0 WHEN 1 THEN 20 ELSE CASE WHEN t.Id % 3 = 0 THEN 70 ELSE 40 END END,
       CASE t.Id % 4 WHEN 0 THEN 'Unpaid' WHEN 1 THEN 'PartiallyPaid' ELSE 'Paid' END,
       CASE WHEN t.Id % 4 IN (2, 3) THEN t.VisitDate END, 'NotRequired'
FROM Treatments t WHERE t.Diagnosis = 'Perf test';

INSERT PatientInvoiceItems (PatientInvoiceId, ServiceId, Price, ToothNumber)
SELECT i.Id, 3, 40, '16' FROM PatientInvoices i WHERE i.InvoiceNumber LIKE 'PERF-%';
INSERT PatientInvoiceItems (PatientInvoiceId, ServiceId, Price)
SELECT i.Id, 2, 30 FROM PatientInvoices i WHERE i.InvoiceNumber LIKE 'PERF-%' AND i.TotalAmount = 70;

INSERT PatientPayments (PatientInvoiceId, PatientId, Amount, PaymentMethod, PaidAt, RecordedByUserId)
SELECT i.Id, i.PatientId, i.PaidAmount, CASE i.Id % 3 WHEN 0 THEN 'Cash' WHEN 1 THEN 'Card' ELSE 'BankTransfer' END, i.IssueDate, @adminId
FROM PatientInvoices i WHERE i.InvoiceNumber LIKE 'PERF-%' AND i.PaidAmount > 0;

-- ---------- Notifications ----------
INSERT Notifications (PatientId, Type, Channel, Status, Message, ScheduledAt, SentAt, IsRead, AttemptCount)
SELECT @firstPatient + n % 20000, CHOOSE(n % 4 + 1, 'Reminder24Hours', 'Reminder1Hour', 'AppointmentApproved', 'General'),
       CASE n % 2 WHEN 0 THEN 'Sms' ELSE 'InApp' END, 'Sent', 'Perf test message', DATEADD(minute, -n * 10, @now), DATEADD(minute, -n * 10, @now),
       CASE WHEN n % 3 = 0 THEN 1 ELSE 0 END, 1
FROM #n WHERE n <= 50000;

-- ---------- Stock ----------
INSERT InventoryItems (Name, Unit, Quantity, MinimumQuantity, Price, IsActive, UpdatedAt)
SELECT CONCAT('ZTest Perf Item ', n), 'box', n % 40, 10, 5, 1, @now FROM #n WHERE n <= 300;
INSERT StockMovements (InventoryItemId, MovementType, QuantityChange, QuantityAfter, Reason, PerformedByUserId, CreatedAt)
SELECT i.Id, 'Usage', -1, i.Quantity, 'Perf test', @adminId, DATEADD(minute, -x.n * 30, @now)
FROM (SELECT Id, Quantity, ROW_NUMBER() OVER (ORDER BY Id) AS rn FROM InventoryItems WHERE Name LIKE 'ZTest Perf Item %') i
JOIN #n x ON x.n % 300 = i.rn - 1 AND x.n <= 10000;

COMMIT;

SELECT (SELECT COUNT(*) FROM Patients) AS Patients, (SELECT COUNT(*) FROM Appointments) AS Appointments,
       (SELECT COUNT(*) FROM Treatments) AS Visits, (SELECT COUNT(*) FROM PatientInvoices) AS Invoices,
       (SELECT COUNT(*) FROM PatientPayments) AS Payments, (SELECT COUNT(*) FROM Notifications) AS Notifications,
       (SELECT COUNT(*) FROM StockMovements) AS StockMovements;
