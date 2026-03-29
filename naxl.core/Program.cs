using naxl.core;

FetchPokemon pokemon = name =>
    Fetch.Request<DomainReq, DomainRes>(new GetPokemon(name))
        .Map(r => r.AsPokemon());

FetchBerry berry = name => 
    Fetch.Request<DomainReq, DomainRes>(new GetBerry(name))
        .Map(r => r.AsBerry());

var program =
    pokemon("pikachu").Zip(
        berry("cheri"),
        (p, b) => $"{p.Name} weighs {p.Weight}; berry {b.Name} has size {b.Size}");
        
var result = await Runner.Execute(program, PokeApi.Fetch);
Console.WriteLine(result);
delegate FetchStep<DomainReq, DomainRes, PokemonDto> FetchPokemon(string name);
delegate FetchStep<DomainReq, DomainRes, BerryDto> FetchBerry(string name);

