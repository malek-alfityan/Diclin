-- Removes everything the end-to-end tests create: users/patients with test phones 0788xxxxxx (+ their dependents and all their
-- appointments, visits, invoices, payments, queue tickets, notifications), 'ZTest ...' items/rooms, the 'Test Crown Visit' service.
-- Never touches the seeded admin or real data. Run by run_all.ps1 after every suite.
SET NOCOUNT ON;
DECLARE @users TABLE (Id int);
INSERT @users SELECT Id FROM Users WHERE PhoneNumber LIKE '0788%';
DECLARE @patients TABLE (Id int);
INSERT @patients SELECT p.Id FROM Patients p WHERE p.UserId IN (SELECT Id FROM @users)
   OR p.GuardianId IN (SELECT p2.Id FROM Patients p2 WHERE p2.UserId IN (SELECT Id FROM @users));
-- Dependents have an account without a phone: include every patient account too
INSERT @users SELECT UserId FROM Patients WHERE Id IN (SELECT Id FROM @patients) AND UserId NOT IN (SELECT Id FROM @users);
DECLARE @dentists TABLE (Id int);
INSERT @dentists SELECT Id FROM Dentists WHERE UserId IN (SELECT Id FROM @users);

-- Inventory test data (items named 'ZTest ...', orders/movements by test users)
DELETE FROM StockMovements WHERE PerformedByUserId IN (SELECT Id FROM @users)
   OR InventoryItemId IN (SELECT Id FROM InventoryItems WHERE Name LIKE 'ZTest %');
DELETE FROM PurchaseOrderItems WHERE PurchaseOrderId IN (SELECT Id FROM PurchaseOrders WHERE CreatedByUserId IN (SELECT Id FROM @users));
DELETE FROM PurchaseOrders WHERE CreatedByUserId IN (SELECT Id FROM @users);
DELETE FROM InventoryItems WHERE Name LIKE 'ZTest %';

-- Queue test data: tickets of test patients/dentists, empty day queues, rooms back to Available
DELETE FROM QueueTickets WHERE PatientId IN (SELECT Id FROM @patients) OR DentistId IN (SELECT Id FROM @dentists);
DELETE FROM WaitingQueues WHERE NOT EXISTS (SELECT 1 FROM QueueTickets t WHERE t.WaitingQueueId = WaitingQueues.Id);
UPDATE DentalRooms SET Status = 'Available', CurrentDentistId = NULL WHERE CurrentDentistId IN (SELECT Id FROM @dentists) OR Status <> 'Available';
DELETE FROM DentalRooms WHERE Name LIKE 'ZTest %';

DELETE FROM PatientPayments WHERE PatientId IN (SELECT Id FROM @patients);
DELETE FROM PatientInvoiceItems WHERE PatientInvoiceId IN (SELECT Id FROM PatientInvoices WHERE PatientId IN (SELECT Id FROM @patients));
DELETE FROM PatientInvoices WHERE PatientId IN (SELECT Id FROM @patients);
DELETE FROM Treatments WHERE PatientId IN (SELECT Id FROM @patients) OR DentistId IN (SELECT Id FROM @dentists);
DELETE FROM TreatmentPlans WHERE PatientId IN (SELECT Id FROM @patients) OR DentistId IN (SELECT Id FROM @dentists);
DELETE FROM Notifications WHERE PatientId IN (SELECT Id FROM @patients);
DELETE FROM Appointments WHERE PatientId IN (SELECT Id FROM @patients) OR DentistId IN (SELECT Id FROM @dentists);
DELETE FROM Patients WHERE Id IN (SELECT Id FROM @patients) AND GuardianId IS NOT NULL;
DELETE FROM Patients WHERE Id IN (SELECT Id FROM @patients);
DELETE FROM DentistWorkingHours WHERE DentistId IN (SELECT Id FROM @dentists);
DELETE FROM Dentists WHERE Id IN (SELECT Id FROM @dentists);
DELETE FROM Secretaries WHERE UserId IN (SELECT Id FROM @users);
DELETE FROM RefreshTokens WHERE UserId IN (SELECT Id FROM @users);
DELETE FROM Users WHERE Id IN (SELECT Id FROM @users);
DELETE FROM Services WHERE Name = 'Test Crown Visit';

SELECT (SELECT COUNT(*) FROM Users) AS Users, (SELECT COUNT(*) FROM Patients) AS Patients, (SELECT COUNT(*) FROM Treatments) AS Treatments,
       (SELECT COUNT(*) FROM TreatmentPlans) AS Plans, (SELECT COUNT(*) FROM PatientInvoices) AS Invoices,
       (SELECT COUNT(*) FROM Appointments) AS Appointments, (SELECT COUNT(*) FROM Services) AS Services;
