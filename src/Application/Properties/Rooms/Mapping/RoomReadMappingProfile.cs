using AutoMapper;
using BHMS_Backend.Application.Properties.Rooms.Queries;
using BHMS_Backend.Domain.Properties;

namespace BHMS_Backend.Application.Properties.Rooms.Mapping;

public sealed class RoomReadMappingProfile : Profile
{
    public RoomReadMappingProfile()
    {
        CreateMap<RoomReadRow, RoomReadDto>()
            .ForCtorParam(
                nameof(RoomReadDto.Id),
                option => option.MapFrom(source => source.Room.Id)
            )
            .ForCtorParam(
                nameof(RoomReadDto.PropertyId),
                option => option.MapFrom(source => source.Room.PropertyId)
            )
            .ForCtorParam(
                nameof(RoomReadDto.BuildingId),
                option => option.MapFrom(source => source.Room.BuildingId)
            )
            .ForCtorParam(
                nameof(RoomReadDto.FloorId),
                option => option.MapFrom(source => source.Room.FloorId)
            )
            .ForCtorParam(
                nameof(RoomReadDto.Code),
                option => option.MapFrom(source => source.Room.Code.Value)
            )
            .ForCtorParam(
                nameof(RoomReadDto.TypeLabel),
                option => option.MapFrom(source => source.Room.TypeLabel)
            )
            .ForCtorParam(
                nameof(RoomReadDto.Area),
                option => option.MapFrom(source => source.Room.Area)
            )
            .ForCtorParam(
                nameof(RoomReadDto.CurrentRentalAmount),
                option => option.MapFrom(source => source.Room.CurrentRentalPrice.Amount)
            )
            .ForCtorParam(
                nameof(RoomReadDto.Capacity),
                option => option.MapFrom(source => source.Room.Capacity)
            )
            .ForCtorParam(
                nameof(RoomReadDto.Status),
                option => option.MapFrom(source => source.Room.Status.ToCanonicalValue())
            )
            .ForCtorParam(
                nameof(RoomReadDto.Version),
                option => option.MapFrom(source => source.Room.Version)
            )
            .ForCtorParam(
                nameof(RoomReadDto.PropertyCode),
                option => option.MapFrom(source => source.Property.Code.Value)
            )
            .ForCtorParam(
                nameof(RoomReadDto.PropertyName),
                option => option.MapFrom(source => source.Property.Name)
            )
            .ForCtorParam(
                nameof(RoomReadDto.BuildingCode),
                option =>
                    option.MapFrom(source =>
                        source.Building == null ? null : source.Building.Code.Value
                    )
            )
            .ForCtorParam(
                nameof(RoomReadDto.BuildingName),
                option =>
                    option.MapFrom(source => source.Building == null ? null : source.Building.Name)
            )
            .ForCtorParam(
                nameof(RoomReadDto.FloorCode),
                option =>
                    option.MapFrom(source => source.Floor == null ? null : source.Floor.Code.Value)
            )
            .ForCtorParam(
                nameof(RoomReadDto.FloorName),
                option => option.MapFrom(source => source.Floor == null ? null : source.Floor.Name)
            )
            .ForCtorParam(
                nameof(RoomReadDto.CurrentOccupantCount),
                option => option.MapFrom(source => source.CurrentOccupantCount)
            );
    }
}
