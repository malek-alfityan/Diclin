using AutoMapper;
using Diclin.Application.DTOs;
using Diclin.Domain.Entities;

namespace Diclin.Application.Mapping;

/// <summary>
/// Mapping for stock items, stock history and material purchase orders.
/// Used by: Inventory service (Secretary, Admin).
///
///   InventoryItem              → InventoryItemDto      (stock list, low-stock list)
///   CreateInventoryItemDto     → InventoryItem         (add an item)
///   UpdateInventoryItemDto     → InventoryItem         (edit/archive an item; never the quantity)
///   StockMovement              → StockMovementDto      (stock history of an item)
///   AdjustStockDto             → StockMovement         (manual stock change; Change → QuantityChange)
///   PurchaseOrder              → PurchaseOrderDto      (orders list and details)
///   PurchaseOrderItem          → PurchaseOrderItemDto  (one order line)
///   CreatePurchaseOrderDto     → PurchaseOrder         (new order: notes only, lines built by the service)
///   UpdatePurchaseOrderDto     → PurchaseOrder         (edit draft order notes; lines rebuilt by the service)
///   CreatePurchaseOrderItemDto → PurchaseOrderItem     (one new order line)
///
/// Not mapped on purpose (set by the service): order lines and line UnitPrice when not given (item price),
/// order Status changes (ChangePurchaseOrderStatusDto, checked by PurchaseOrderService), deliveries (ReceivePurchaseOrderDto
/// → ReceivedQuantity per line + stock movements), QuantityAfter, PerformedByUserId.
/// The opening quantity of a new item is mapped and then written as the first StockMovement row by InventoryService.
/// </summary>
public class InventoryMappingProfile : Profile
{
    public InventoryMappingProfile()
    {
        CreateMap<InventoryItem, InventoryItemDto>();
        CreateMap<CreateInventoryItemDto, InventoryItem>(MemberList.Source);
        CreateMap<UpdateInventoryItemDto, InventoryItem>(MemberList.Source);

        CreateMap<StockMovement, StockMovementDto>()
            .ForMember(dto => dto.InventoryItemName, options => options.MapFrom(movement => movement.InventoryItem.Name))
            .ForMember(dto => dto.PerformedByName, options => options.MapFrom(movement => movement.PerformedByUser.FullName));

        CreateMap<AdjustStockDto, StockMovement>(MemberList.Source)
            .ForMember(movement => movement.QuantityChange, options => options.MapFrom(dto => dto.Change));

        CreateMap<PurchaseOrder, PurchaseOrderDto>()
            .ForMember(dto => dto.CreatedByName, options => options.MapFrom(order => order.CreatedByUser.FullName))
            .ForMember(dto => dto.ReceivedCost, options => options.MapFrom(order => order.Items.Sum(line => line.UnitPrice * line.ReceivedQuantity)));

        CreateMap<PurchaseOrderItem, PurchaseOrderItemDto>()
            .ForMember(dto => dto.InventoryItemName, options => options.MapFrom(item => item.InventoryItem.Name));

        CreateMap<CreatePurchaseOrderDto, PurchaseOrder>(MemberList.Source)
            .ForSourceMember(dto => dto.Items, options => options.DoNotValidate())
            .ForMember(order => order.Items, options => options.Ignore());

        CreateMap<UpdatePurchaseOrderDto, PurchaseOrder>(MemberList.Source)
            .ForSourceMember(dto => dto.Items, options => options.DoNotValidate())
            .ForMember(order => order.Items, options => options.Ignore());

        CreateMap<CreatePurchaseOrderItemDto, PurchaseOrderItem>(MemberList.Source)
            .ForSourceMember(dto => dto.UnitPrice, options => options.DoNotValidate())
            .ForMember(item => item.UnitPrice, options => options.Ignore())
            .ForMember(item => item.ReceivedQuantity, options => options.Ignore());
    }
}
