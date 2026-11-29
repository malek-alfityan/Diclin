using AutoMapper;
using Diclin.Application.DTOs;
using Diclin.Domain.Entities;

namespace Diclin.Application.Mapping;

/// <summary>
/// Mapping for services (price list), patient invoices and payments.
/// Used by: Service catalog (Admin), billing service (Secretary; Patient reads own).
///
///   Service                     → ServiceDto                (price list, service picker)
///   CreateServiceDto            → Service                   (Admin adds a service)
///   UpdateServiceDto            → Service                   (Admin edits a service)
///   PatientInvoice              → PatientInvoiceSummaryDto  (invoice lists)
///   PatientInvoice              → PatientInvoiceDto         (invoice page with lines and payments)
///   PatientInvoiceItem          → PatientInvoiceItemDto     (one invoice line)
///   CreatePatientInvoiceItemDto → PatientInvoiceItem        (line added from a visit)
///   PatientPayment              → PatientPaymentDto         (payment history)
///   RecordPaymentDto            → PatientPayment            (secretary records a payment)
///   CreateReceptionInvoiceDto   → PatientInvoice            (reception invoice, waits for the dentist's review; lines built by the service)
///   RecordRefundDto             → PatientPayment            (admin refund/correction; the service makes the amount negative)
///
/// Not mapped on purpose (set by the service): line Price when not given (service's catalog price),
/// invoice totals and PaymentStatus (calculated), payment PatientId/RecordedByUserId/PaidAt.
/// </summary>
public class BillingMappingProfile : Profile
{
    public BillingMappingProfile()
    {
        CreateMap<Service, ServiceDto>();
        CreateMap<CreateServiceDto, Service>(MemberList.Source);
        CreateMap<UpdateServiceDto, Service>(MemberList.Source);

        CreateMap<PatientInvoice, PatientInvoiceSummaryDto>()
            .ForMember(dto => dto.PatientName, options => options.MapFrom(invoice => invoice.Patient.User.FullName))
            .ForMember(dto => dto.DentistName, options => options.MapFrom(invoice => invoice.Dentist != null ? invoice.Dentist.User.FullName : null));

        CreateMap<PatientInvoice, PatientInvoiceDto>()
            .IncludeBase<PatientInvoice, PatientInvoiceSummaryDto>()
            .ForMember(dto => dto.CreatedByName, options => options.MapFrom(invoice => invoice.CreatedByUser != null ? invoice.CreatedByUser.FullName : null))
            .ForMember(dto => dto.ReviewedByName, options => options.MapFrom(invoice => invoice.ReviewedByUser != null ? invoice.ReviewedByUser.FullName : null))
            .ForMember(dto => dto.Payments, options => options.MapFrom(invoice => invoice.Payments.OrderByDescending(p => p.PaidAt)));

        CreateMap<PatientInvoiceItem, PatientInvoiceItemDto>()
            .ForMember(dto => dto.ServiceName, options => options.MapFrom(item => item.Service.Name));

        CreateMap<CreatePatientInvoiceItemDto, PatientInvoiceItem>(MemberList.Source)
            .ForSourceMember(dto => dto.Price, options => options.DoNotValidate())
            .ForMember(item => item.Price, options => options.Ignore());

        CreateMap<PatientPayment, PatientPaymentDto>()
            .ForMember(dto => dto.InvoiceNumber, options => options.MapFrom(payment => payment.PatientInvoice.InvoiceNumber))
            .ForMember(dto => dto.RecordedByName, options => options.MapFrom(payment => payment.RecordedByUser.FullName));

        CreateMap<RecordPaymentDto, PatientPayment>(MemberList.Source);

        CreateMap<RecordRefundDto, PatientPayment>(MemberList.Source);

        CreateMap<CreateReceptionInvoiceDto, PatientInvoice>(MemberList.Source)
            .ForSourceMember(dto => dto.Items, options => options.DoNotValidate())
            .ForMember(invoice => invoice.Items, options => options.Ignore());
    }
}
