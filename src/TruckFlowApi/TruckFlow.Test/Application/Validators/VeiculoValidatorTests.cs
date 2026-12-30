using TruckFlow.Application.Validators.Veiculo;
using TruckFlow.Domain.Dto.Veiculo;
using TruckFlow.Domain.Enums;

namespace TruckFlow.Test.Application.Validators;

public class VeiculoValidatorTests
{
    private readonly VeiculoCreateValidator _create = new();
    private readonly VeiculoUpdateValidator _update = new();

    [Fact]
    public void Create_TipoVeiculoValido_PassaSemErros()
    {
        Assert.True(_create.Validate(Create(TipoVeiculo.Vanderleia)).IsValid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(99)]
    public void Create_TipoVeiculoForaDoEnum_RetornaErro(int valor)
    {
        var resultado = _create.Validate(Create((TipoVeiculo)valor));

        Assert.False(resultado.IsValid);
        Assert.Contains(resultado.Errors, e => e.PropertyName == "TipoVeiculo");
    }

    [Fact]
    public void Update_TipoVeiculoValido_PassaSemErros()
    {
        Assert.True(_update.Validate(Update(TipoVeiculo.Vanderleia)).IsValid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(99)]
    public void Update_TipoVeiculoForaDoEnum_RetornaErro(int valor)
    {
        var resultado = _update.Validate(Update((TipoVeiculo)valor));

        Assert.False(resultado.IsValid);
        Assert.Contains(resultado.Errors, e => e.PropertyName == "TipoVeiculo");
    }

    private static VeiculoCreateDto Create(TipoVeiculo tipo) =>
        new() { Placa = "RQT4E21", TipoVeiculo = tipo, MotoristaId = Guid.NewGuid() };

    private static VeiculoUpdateDto Update(TipoVeiculo tipo) =>
        new() { Placa = "RQT4E21", TipoVeiculo = tipo, MotoristaId = Guid.NewGuid() };
}
