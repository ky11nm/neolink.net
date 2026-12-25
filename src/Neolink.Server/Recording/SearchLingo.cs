// Copyright (c) 2026 Oluwabori Olaleye
// Licensed under the GNU Affero General Public License v3.0; see the LICENSE file
// in the repository root.
using System.Text;
using System.Text.RegularExpressions;

namespace Neolink.Recording;

/// <summary>Multilingual front-end for EventSearch: rewrites the closed
/// vocabulary (dates, labels, negators, connectives) of the non-English UI
/// languages into English so the one grammar serves them all. Open vocabulary
/// is left alone: untranslated words become keywords and take the AI-translate
/// path.</summary>
internal static class SearchLingo
{
    static SearchLingo()
    {
        // Queries are typed lazily: every accented key also matches unaccented.
        foreach (var map in Maps.Values)
            foreach (var (k, v) in map.ToArray())
            {
                var f = Fold(k);
                if (f != k) map.TryAdd(f, v);
            }
    }

    /// <summary>Translates s in place when a supported language beats English
    /// on token count. dayFirst: continental queries read 3/8 as 3 August.
    /// foreign: the query is non-English (for Korean, only when untranslated
    /// Hangul remains so structured Korean queries skip the LLM call).</summary>
    public static string Normalize(string s, out bool dayFirst, out bool foreign)
    {
        dayFirst = false;
        foreign = false;
        s = s.Replace('’', '\'');
        if (HasHangul(s))
        {
            s = NormalizeKorean(s);
            dayFirst = false;
            foreign = HasHangul(s);
            return Fold(s);
        }
        var tokens = Regex.Matches(s, @"[\p{L}\p{N}]+(?:['-][\p{L}\p{N}]+)*")
            .Select(m => m.Value).ToList();
        string? best = null;
        int bestScore = 0;
        foreach (var (lang, map) in Maps)
        {
            int score = tokens.Count(map.ContainsKey);
            if (score > bestScore) { best = lang; bestScore = score; }
        }
        // Strictly beat English: "pies yesterday" is English pastry, not Polish dogs.
        if (best == null || bestScore <= tokens.Count(EventSearch.EnglishVocab.Contains))
        {
            s = Regex.Replace(s, @"[\p{L}\p{N}]+",
                m => Slang.TryGetValue(m.Value, out var v) ? v : m.Value);
            return Fold(s);
        }
        dayFirst = true;
        foreign = true;
        var chosen = Maps[best];
        // Prefix-ago becomes the grammar's postfix form before tokens translate;
        // only a following unit word triggers it, so es "ha llegado" stays put.
        var agoPrefix = best switch
        {
            "fr" => @"\bil y a",
            "es" => @"\b(?:hace|h[áa])",
            "pt" => @"\bh[áa]",
            "de" => @"\bvor",
            _ => null,
        };
        if (agoPrefix != null)
            s = Regex.Replace(s, agoPrefix + @"\s+(\S+)\s+(\p{L}+)", m =>
                chosen.TryGetValue(m.Groups[2].Value, out var u) && AgoUnits.Contains(u)
                    ? m.Groups[1].Value + " " + m.Groups[2].Value + " ago"
                    : m.Value);
        if (best == "es") s = Regex.Replace(s, @"\bfin de semana\b", "weekend");
        if (best == "pt") s = Regex.Replace(s, @"\bfim de semana\b", "weekend");
        if (best is "fr" or "pt")
            s = Regex.Replace(s, @"\b(\d{1,2})h(\d{2})?\b",
                m => m.Groups[1].Value + ":" + (m.Groups[2].Success ? m.Groups[2].Value : "00"));
        s = Regex.Replace(s, @"[\p{L}\p{N}]+(?:['-][\p{L}\p{N}]+)*",
            m => chosen.TryGetValue(m.Value, out var en) ? en : m.Value);
        // Postpositive adjectives land backwards: "week last" → "last week".
        s = Regex.Replace(s,
            @"\b(weekend|weeks?|months?|nights?|days?|hours?|mornings?|afternoons?|evenings?|monday|tuesday|wednesday|thursday|friday|saturday|sunday)\s+(last|this|past)\b",
            "$2 $1");
        s = Regex.Replace(s, @"\b(\d{1,3})\s+(last|past)\s+(minutes?|hours?|days?|weeks?|months?)\b", "$2 $1 $3");
        s = Regex.Replace(s, @"\b(at|around|between)\s+the\s+(\d)", "$1 $2"); // "a las 3"
        return Fold(s);
    }

    /// <summary>Diacritics fold to ASCII so leftover keywords still tokenize.
    /// Explicit table: InvariantGlobalization makes Normalize(FormD) a no-op.</summary>
    private static string Fold(string s)
    {
        if (s.All(char.IsAscii)) return s;
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
            switch (c)
            {
                case 'á' or 'à' or 'â' or 'ã' or 'ä' or 'å' or 'ą': sb.Append('a'); break;
                case 'ç' or 'ć': sb.Append('c'); break;
                case 'é' or 'è' or 'ê' or 'ë' or 'ę': sb.Append('e'); break;
                case 'í' or 'ì' or 'î' or 'ï': sb.Append('i'); break;
                case 'ñ' or 'ń': sb.Append('n'); break;
                case 'ó' or 'ò' or 'ô' or 'õ' or 'ö' or 'ø': sb.Append('o'); break;
                case 'ú' or 'ù' or 'û' or 'ü': sb.Append('u'); break;
                case 'ý' or 'ÿ': sb.Append('y'); break;
                case 'ś': sb.Append('s'); break;
                case 'ź' or 'ż': sb.Append('z'); break;
                case 'ł': sb.Append('l'); break;
                case 'ß': sb.Append("ss"); break;
                case 'œ': sb.Append("oe"); break;
                case 'æ': sb.Append("ae"); break;
                default: sb.Append(c); break;
            }
        return sb.ToString();
    }

    private static readonly HashSet<string> AgoUnits = new(StringComparer.Ordinal)
        { "minutes", "hour", "hours", "day", "days", "week", "weeks", "month", "months" };

    // English texting shorthand, applied only on the English path.
    private static readonly Dictionary<string, string> Slang = new(StringComparer.Ordinal)
    {
        ["nite"] = "night", ["tonite"] = "tonight", ["2day"] = "today", ["2nite"] = "tonight",
        ["yday"] = "yesterday", ["yest"] = "yesterday", ["btwn"] = "between", ["thru"] = "until",
        ["wk"] = "week", ["wks"] = "weeks", ["hr"] = "hour", ["hrs"] = "hours", ["mins"] = "minutes",
    };

    private static readonly Dictionary<string, Dictionary<string, string>> Maps = new()
    {
        ["fr"] = new(StringComparer.Ordinal)
        {
            ["hier"] = "yesterday", ["aujourd'hui"] = "today", ["avant-hier"] = "day before yesterday",
            ["matin"] = "morning",
            ["matinée"] = "morning", ["après-midi"] = "afternoon", ["soir"] = "evening",
            ["soirée"] = "evening", ["nuit"] = "night", ["midi"] = "noon", ["minuit"] = "midnight",
            ["dernier"] = "last", ["dernière"] = "last", ["derniers"] = "last", ["dernières"] = "last",
            ["passé"] = "past", ["passée"] = "past", ["animal"] = "animal", ["semaine"] = "week", ["semaines"] = "weeks",
            ["mois"] = "month", ["jour"] = "day", ["jours"] = "days", ["journée"] = "day",
            ["heure"] = "hour", ["heures"] = "hours", ["minutes"] = "minutes",
            ["week-end"] = "weekend", ["depuis"] = "since", ["avant"] = "before", ["après"] = "after",
            ["jusqu'à"] = "until", ["entre"] = "between", ["vers"] = "around", ["à"] = "at",
            ["et"] = "and", ["ou"] = "or", ["sans"] = "without", ["aucun"] = "no", ["aucune"] = "no",
            ["pas"] = "not", ["le"] = "the", ["la"] = "the", ["les"] = "the", ["de"] = "the",
            ["du"] = "the", ["des"] = "the", ["un"] = "a", ["une"] = "a", ["ce"] = "this",
            ["cet"] = "this", ["cette"] = "this", ["sur"] = "on", ["dans"] = "in",
            ["pendant"] = "during",
            ["voiture"] = "car", ["voitures"] = "cars", ["véhicule"] = "vehicle",
            ["véhicules"] = "vehicles", ["camion"] = "truck", ["moto"] = "motorcycle",
            ["chien"] = "dog", ["chiens"] = "dogs", ["chat"] = "cat", ["chats"] = "cats",
            ["animaux"] = "animals", ["oiseau"] = "bird", ["personne"] = "person",
            ["personnes"] = "people", ["gens"] = "people", ["homme"] = "man", ["femme"] = "woman",
            ["quelqu'un"] = "someone", ["enfant"] = "child", ["colis"] = "package",
            ["livraison"] = "delivery", ["sonnette"] = "doorbell", ["visiteur"] = "visitor",
            ["mouvement"] = "motion", ["suspect"] = "suspicious", ["suspecte"] = "suspicious",
            ["dangereux"] = "dangerous",
            ["lundi"] = "monday", ["mardi"] = "tuesday", ["mercredi"] = "wednesday",
            ["jeudi"] = "thursday", ["vendredi"] = "friday", ["samedi"] = "saturday",
            ["dimanche"] = "sunday",
            ["janvier"] = "january", ["février"] = "february", ["mars"] = "march",
            ["avril"] = "april", ["mai"] = "may", ["juin"] = "june", ["juillet"] = "july",
            ["août"] = "august", ["septembre"] = "september", ["octobre"] = "october",
            ["novembre"] = "november", ["décembre"] = "december",
            ["deux"] = "two", ["trois"] = "three", ["quatre"] = "four", ["cinq"] = "five",
            ["sept"] = "seven", ["huit"] = "eight", ["neuf"] = "nine", ["dix"] = "ten",
        },
        ["de"] = new(StringComparer.Ordinal)
        {
            ["gestern"] = "yesterday", ["heute"] = "today", ["vorgestern"] = "day before yesterday",
            ["morgens"] = "morning", ["morgen"] = "morning", ["vormittag"] = "morning",
            ["nachmittag"] = "afternoon", ["nachmittags"] = "afternoon", ["abend"] = "evening",
            ["abends"] = "evening", ["nacht"] = "night", ["nachts"] = "night", ["mittag"] = "noon",
            ["mitternacht"] = "midnight", ["letzte"] = "last", ["letzten"] = "last",
            ["letzter"] = "last", ["letztes"] = "last", ["vergangene"] = "past",
            ["vergangenen"] = "past", ["woche"] = "week", ["wochen"] = "weeks", ["monat"] = "month",
            ["monate"] = "months", ["monaten"] = "months", ["tag"] = "day", ["tage"] = "days",
            ["tagen"] = "days", ["stunde"] = "hour", ["stunden"] = "hours", ["minuten"] = "minutes",
            ["wochenende"] = "weekend", ["seit"] = "since", ["bis"] = "until", ["vor"] = "before",
            ["nach"] = "after", ["zwischen"] = "between", ["von"] = "from", ["um"] = "at",
            ["gegen"] = "around", ["und"] = "and", ["oder"] = "or", ["ohne"] = "without",
            ["kein"] = "no", ["keine"] = "no", ["keinen"] = "no", ["nicht"] = "not",
            ["der"] = "the", ["die"] = "the", ["das"] = "the", ["den"] = "the", ["dem"] = "the",
            ["ein"] = "a", ["eine"] = "a", ["einen"] = "a", ["diese"] = "this", ["dieser"] = "this",
            ["dieses"] = "this", ["im"] = "in", ["am"] = "on", ["während"] = "during",
            ["auto"] = "car", ["autos"] = "cars", ["wagen"] = "car", ["fahrzeug"] = "vehicle",
            ["fahrzeuge"] = "vehicles", ["lastwagen"] = "truck", ["lkw"] = "truck",
            ["motorrad"] = "motorcycle", ["hund"] = "dog", ["hunde"] = "dogs", ["katze"] = "cat",
            ["katzen"] = "cats", ["tier"] = "animal", ["tiere"] = "animals", ["vogel"] = "bird",
            ["personen"] = "people", ["leute"] = "people", ["mann"] = "man", ["frau"] = "woman",
            ["jemand"] = "someone", ["kind"] = "child", ["paket"] = "package",
            ["pakete"] = "packages", ["lieferung"] = "delivery", ["klingel"] = "doorbell",
            ["türklingel"] = "doorbell", ["besucher"] = "visitor", ["bewegung"] = "motion",
            ["verdächtig"] = "suspicious", ["gefährlich"] = "dangerous",
            ["montag"] = "monday", ["dienstag"] = "tuesday", ["mittwoch"] = "wednesday",
            ["donnerstag"] = "thursday", ["freitag"] = "friday", ["samstag"] = "saturday",
            ["sonnabend"] = "saturday", ["sonntag"] = "sunday",
            ["januar"] = "january", ["februar"] = "february", ["märz"] = "march",
            ["juni"] = "june", ["juli"] = "july", ["oktober"] = "october", ["dezember"] = "december",
            ["zwei"] = "two", ["drei"] = "three", ["vier"] = "four", ["fünf"] = "five",
            ["sechs"] = "six", ["sieben"] = "seven", ["acht"] = "eight", ["neun"] = "nine",
            ["zehn"] = "ten", ["einer"] = "a", ["einem"] = "a",
        },
        ["es"] = new(StringComparer.Ordinal)
        {
            ["ayer"] = "yesterday", ["hoy"] = "today", ["anoche"] = "last night",
            ["anteayer"] = "day before yesterday", ["mañana"] = "morning", ["tarde"] = "afternoon",
            ["noche"] = "night", ["mediodía"] = "noon", ["medianoche"] = "midnight",
            ["última"] = "last", ["último"] = "last", ["últimas"] = "last", ["últimos"] = "last",
            ["pasada"] = "last", ["pasado"] = "last", ["semana"] = "week", ["semanas"] = "weeks",
            ["mes"] = "month", ["meses"] = "months", ["día"] = "day", ["días"] = "days",
            ["hora"] = "hour", ["horas"] = "hours", ["minutos"] = "minutes", ["desde"] = "since",
            ["hasta"] = "until", ["antes"] = "before", ["después"] = "after", ["entre"] = "between",
            ["y"] = "and", ["o"] = "or", ["u"] = "or", ["sin"] = "without", ["ningún"] = "no",
            ["ninguna"] = "no", ["el"] = "the", ["la"] = "the", ["los"] = "the", ["las"] = "the",
            ["del"] = "the", ["al"] = "at", ["un"] = "a", ["una"] = "a", ["este"] = "this",
            ["esta"] = "this", ["en"] = "in", ["a"] = "at", ["por"] = "in",
            ["de"] = "of", ["durante"] = "during", ["animal"] = "animal",
            ["coche"] = "car", ["coches"] = "cars", ["carro"] = "car", ["carros"] = "cars",
            ["auto"] = "car", ["vehículo"] = "vehicle", ["vehículos"] = "vehicles",
            ["camión"] = "truck", ["camioneta"] = "truck", ["moto"] = "motorcycle",
            ["perro"] = "dog", ["perros"] = "dogs", ["gato"] = "cat", ["gatos"] = "cats",
            ["animales"] = "animals", ["pájaro"] = "bird", ["persona"] = "person",
            ["personas"] = "people", ["gente"] = "people", ["hombre"] = "man", ["mujer"] = "woman",
            ["alguien"] = "someone", ["niño"] = "child", ["niña"] = "child",
            ["paquete"] = "package", ["paquetes"] = "packages", ["entrega"] = "delivery",
            ["timbre"] = "doorbell", ["visitante"] = "visitor", ["movimiento"] = "motion",
            ["sospechoso"] = "suspicious", ["peligroso"] = "dangerous",
            ["lunes"] = "monday", ["martes"] = "tuesday", ["miércoles"] = "wednesday",
            ["jueves"] = "thursday", ["viernes"] = "friday", ["sábado"] = "saturday",
            ["domingo"] = "sunday",
            ["enero"] = "january", ["febrero"] = "february", ["marzo"] = "march",
            ["abril"] = "april", ["mayo"] = "may", ["junio"] = "june", ["julio"] = "july",
            ["agosto"] = "august", ["septiembre"] = "september", ["octubre"] = "october",
            ["noviembre"] = "november", ["diciembre"] = "december",
            ["dos"] = "two", ["tres"] = "three", ["cuatro"] = "four", ["cinco"] = "five",
            ["seis"] = "six", ["siete"] = "seven", ["ocho"] = "eight", ["nueve"] = "nine",
            ["diez"] = "ten",
        },
        ["nl"] = new(StringComparer.Ordinal)
        {
            ["gisteren"] = "yesterday", ["vandaag"] = "today", ["eergisteren"] = "day before yesterday",
            ["vanavond"] = "tonight", ["vannacht"] = "tonight", ["vanmorgen"] = "this morning",
            ["vanochtend"] = "this morning", ["vanmiddag"] = "this afternoon",
            ["ochtend"] = "morning", ["middag"] = "afternoon", ["avond"] = "evening",
            ["nacht"] = "night", ["laatste"] = "last", ["vorige"] = "last", ["afgelopen"] = "past",
            ["week"] = "week", ["weken"] = "weeks", ["maand"] = "month", ["maanden"] = "months", ["dag"] = "day",
            ["dagen"] = "days", ["uur"] = "hour", ["uren"] = "hours", ["minuten"] = "minutes",
            ["sinds"] = "since", ["tot"] = "until", ["voor"] = "before", ["na"] = "after",
            ["tussen"] = "between", ["van"] = "from", ["om"] = "at", ["rond"] = "around",
            ["en"] = "and", ["of"] = "or", ["zonder"] = "without", ["geen"] = "no",
            ["niet"] = "not", ["de"] = "the", ["het"] = "the", ["een"] = "a", ["deze"] = "this",
            ["dit"] = "this", ["geleden"] = "ago", ["op"] = "on", ["tijdens"] = "during",
            ["auto"] = "car", ["auto's"] = "cars", ["autos"] = "cars", ["voertuig"] = "vehicle",
            ["voertuigen"] = "vehicles", ["vrachtwagen"] = "truck", ["hond"] = "dog",
            ["honden"] = "dogs", ["kat"] = "cat", ["katten"] = "cats", ["dier"] = "animal",
            ["dieren"] = "animals", ["vogel"] = "bird", ["persoon"] = "person",
            ["personen"] = "people", ["mensen"] = "people", ["iemand"] = "someone",
            ["vrouw"] = "woman", ["kind"] = "child", ["pakket"] = "package",
            ["pakketten"] = "packages", ["bezorging"] = "delivery", ["deurbel"] = "doorbell",
            ["bezoeker"] = "visitor", ["beweging"] = "motion", ["verdacht"] = "suspicious",
            ["gevaarlijk"] = "dangerous",
            ["maandag"] = "monday", ["dinsdag"] = "tuesday", ["woensdag"] = "wednesday",
            ["donderdag"] = "thursday", ["vrijdag"] = "friday", ["zaterdag"] = "saturday",
            ["zondag"] = "sunday",
            ["januari"] = "january", ["februari"] = "february", ["maart"] = "march",
            ["mei"] = "may", ["juni"] = "june", ["juli"] = "july", ["augustus"] = "august",
            ["oktober"] = "october",
            ["één"] = "one", ["twee"] = "two", ["drie"] = "three", ["vier"] = "four",
            ["vijf"] = "five", ["zes"] = "six", ["zeven"] = "seven", ["negen"] = "nine",
            ["tien"] = "ten",
        },
        ["pt"] = new(StringComparer.Ordinal)
        {
            ["ontem"] = "yesterday", ["hoje"] = "today", ["anteontem"] = "day before yesterday",
            ["manhã"] = "morning", ["tarde"] = "afternoon", ["noite"] = "night",
            ["meio-dia"] = "noon", ["meia-noite"] = "midnight", ["última"] = "last",
            ["último"] = "last", ["últimas"] = "last", ["últimos"] = "last", ["passada"] = "last",
            ["passado"] = "last", ["semana"] = "week", ["semanas"] = "weeks", ["mês"] = "month",
            ["meses"] = "months", ["dia"] = "day", ["dias"] = "days", ["hora"] = "hour",
            ["horas"] = "hours", ["minutos"] = "minutes", ["desde"] = "since", ["até"] = "until",
            ["antes"] = "before", ["depois"] = "after", ["entre"] = "between", ["e"] = "and",
            ["ou"] = "or", ["sem"] = "without", ["nenhum"] = "no", ["nenhuma"] = "no",
            ["não"] = "not", ["o"] = "the", ["a"] = "the", ["os"] = "the", ["as"] = "the",
            ["do"] = "the", ["da"] = "the", ["dos"] = "the", ["das"] = "the", ["um"] = "a",
            ["uma"] = "a", ["este"] = "this", ["esta"] = "this", ["em"] = "in", ["no"] = "in",
            ["na"] = "in", ["nos"] = "in", ["nas"] = "in", ["às"] = "at", ["ao"] = "at",
            ["pela"] = "in", ["pelo"] = "in", ["de"] = "of", ["durante"] = "during",
            ["carro"] = "car", ["carros"] = "cars", ["veículo"] = "vehicle",
            ["veículos"] = "vehicles", ["caminhão"] = "truck", ["camião"] = "truck",
            ["moto"] = "motorcycle", ["cachorro"] = "dog", ["cachorros"] = "dogs",
            ["cão"] = "dog", ["cães"] = "dogs", ["gato"] = "cat", ["gatos"] = "cats",
            ["animais"] = "animals", ["pássaro"] = "bird", ["pessoa"] = "person",
            ["pessoas"] = "people", ["homem"] = "man", ["mulher"] = "woman",
            ["alguém"] = "someone", ["criança"] = "child", ["pacote"] = "package",
            ["encomenda"] = "package", ["entrega"] = "delivery", ["campainha"] = "doorbell",
            ["visitante"] = "visitor", ["movimento"] = "motion", ["suspeito"] = "suspicious",
            ["perigoso"] = "dangerous",
            ["segunda"] = "monday", ["segunda-feira"] = "monday", ["terça"] = "tuesday",
            ["terça-feira"] = "tuesday", ["quarta"] = "wednesday", ["quarta-feira"] = "wednesday",
            ["quinta"] = "thursday", ["quinta-feira"] = "thursday", ["sexta"] = "friday",
            ["sexta-feira"] = "friday", ["sábado"] = "saturday", ["domingo"] = "sunday",
            ["janeiro"] = "january", ["fevereiro"] = "february", ["março"] = "march",
            ["abril"] = "april", ["maio"] = "may", ["junho"] = "june", ["julho"] = "july",
            ["agosto"] = "august", ["setembro"] = "september", ["outubro"] = "october",
            ["novembro"] = "november", ["dezembro"] = "december",
            ["dois"] = "two", ["duas"] = "two", ["três"] = "three", ["quatro"] = "four",
            ["cinco"] = "five", ["seis"] = "six", ["sete"] = "seven", ["oito"] = "eight",
            ["nove"] = "nine", ["dez"] = "ten",
        },
        ["pl"] = new(StringComparer.Ordinal)
        {
            ["wczoraj"] = "yesterday", ["dzisiaj"] = "today", ["dziś"] = "today",
            ["przedwczoraj"] = "day before yesterday", ["rano"] = "morning",
            ["popołudnie"] = "afternoon", ["popołudniu"] = "afternoon", ["wieczór"] = "evening",
            ["wieczorem"] = "evening", ["noc"] = "night", ["nocy"] = "night",
            ["południe"] = "noon", ["północ"] = "midnight", ["ostatni"] = "last",
            ["ostatnia"] = "last", ["ostatnie"] = "last", ["ostatnich"] = "last",
            ["ostatnim"] = "last", ["zeszły"] = "last", ["zeszła"] = "last", ["zeszłym"] = "last",
            ["zeszłej"] = "last", ["tydzień"] = "week", ["tygodnia"] = "week",
            ["tygodniu"] = "week", ["tygodnie"] = "weeks", ["tygodni"] = "weeks",
            ["miesiąc"] = "month", ["miesiąca"] = "month", ["miesiącu"] = "month",
            ["miesiące"] = "months", ["miesięcy"] = "months", ["dzień"] = "day", ["dni"] = "days",
            ["dniu"] = "day", ["godzina"] = "hour", ["godziny"] = "hours", ["godzin"] = "hours",
            ["godzinę"] = "hour", ["minut"] = "minutes", ["od"] = "since", ["do"] = "until",
            ["przed"] = "before", ["po"] = "after", ["między"] = "between",
            ["pomiędzy"] = "between", ["i"] = "and", ["oraz"] = "and", ["lub"] = "or",
            ["albo"] = "or", ["bez"] = "without", ["żaden"] = "no", ["żadnych"] = "no",
            ["nie"] = "not", ["w"] = "in", ["temu"] = "ago", ["ten"] = "this", ["ta"] = "this",
            ["podczas"] = "during",
            ["samochód"] = "car", ["samochody"] = "cars", ["samochodów"] = "cars",
            ["auto"] = "car", ["pojazd"] = "vehicle", ["pojazdy"] = "vehicles",
            ["ciężarówka"] = "truck", ["motocykl"] = "motorcycle", ["pies"] = "dog",
            ["psy"] = "dogs", ["psów"] = "dogs", ["psa"] = "dog", ["kot"] = "cat",
            ["koty"] = "cats", ["kota"] = "cat", ["zwierzę"] = "animal",
            ["zwierzęta"] = "animals", ["ptak"] = "bird", ["osoba"] = "person",
            ["osoby"] = "people", ["ludzie"] = "people", ["ktoś"] = "someone",
            ["mężczyzna"] = "man", ["kobieta"] = "woman", ["dziecko"] = "child",
            ["paczka"] = "package", ["paczki"] = "packages", ["przesyłka"] = "package",
            ["dostawa"] = "delivery", ["dzwonek"] = "doorbell", ["gość"] = "visitor",
            ["ruch"] = "motion", ["podejrzany"] = "suspicious", ["niebezpieczny"] = "dangerous",
            ["poniedziałek"] = "monday", ["wtorek"] = "tuesday", ["środa"] = "wednesday",
            ["środę"] = "wednesday", ["czwartek"] = "thursday", ["piątek"] = "friday",
            ["sobota"] = "saturday", ["sobotę"] = "saturday", ["niedziela"] = "sunday",
            ["niedzielę"] = "sunday",
            ["styczeń"] = "january", ["stycznia"] = "january", ["luty"] = "february",
            ["lutego"] = "february", ["marzec"] = "march", ["marca"] = "march",
            ["kwiecień"] = "april", ["kwietnia"] = "april", ["maja"] = "may",
            ["czerwiec"] = "june", ["czerwca"] = "june", ["lipiec"] = "july", ["lipca"] = "july",
            ["sierpień"] = "august", ["sierpnia"] = "august", ["wrzesień"] = "september",
            ["września"] = "september", ["październik"] = "october",
            ["października"] = "october", ["listopad"] = "november", ["listopada"] = "november",
            ["grudzień"] = "december", ["grudnia"] = "december",
            ["jeden"] = "one", ["dwa"] = "two", ["dwie"] = "two", ["trzy"] = "three",
            ["cztery"] = "four", ["pięć"] = "five", ["sześć"] = "six", ["siedem"] = "seven",
            ["osiem"] = "eight", ["dziewięć"] = "nine", ["dziesięć"] = "ten",
        },
    };

    // ---- Korean (ko) ---------------------------------------------------

    private static readonly string[] KoMonths =
        { "jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec" };

    // Longest-first so compound particles match before single-char ones.
    private static readonly string[] KoCameraParticles =
        { "쪽에서", "에서는", "에서도", "에서", "쪽", "에", "의", "은", "는", "이", "가", "을", "를", "도", "만" };

    private static readonly string[] KoParticlesGeneral =
    {
        "들이", "들은", "들을", "들의", "들에", "들과", "에서", "부터", "까지", "으로",
        "이랑", "이나", "하고", "에는", "에도", "에만",
        "은", "는", "이", "가", "을", "를", "의", "에", "로", "와", "과", "도", "만", "랑", "나", "들",
    };

    // Strict allowlist for 1-char stems (차, 개, 새, 애) so words like "차도", "차로", "새로" never misfire.
    private static readonly string[] KoParticles1Char =
    {
        "들이", "들은", "들을", "들의", "들에", "들과", "이랑", "이나",
        "은", "는", "이", "가", "을", "를", "들", "만", "와", "과", "랑", "나",
    };

    private static readonly HashSet<string> KoreanSuffixes = new(StringComparer.Ordinal)
    {
        "쪽에서", "에서는", "에서도", "에서", "부터", "까지", "으로", "이랑", "이나", "하고",
        "에는", "에도", "에만", "들은", "들이", "들을", "들의", "들에", "들과",
        "은", "는", "이", "가", "을", "를", "의", "에", "로", "와", "과", "도", "만", "랑", "나", "들", "색",
    };

    internal static bool HasHangul(string s)
    {
        foreach (var c in s)
            if (c is (>= '\uAC00' and <= '\uD7A3') or (>= '\u3131' and <= '\u318E'))
                return true;
        return false;
    }

    internal static int KoreanCameraParticleLength(string s, int pos)
    {
        if (pos < 0 || pos >= s.Length) return 0;
        var span = s.AsSpan(pos);
        foreach (var p in KoCameraParticles)
        {
            if (span.StartsWith(p, StringComparison.Ordinal)
                && (pos + p.Length >= s.Length || !char.IsLetterOrDigit(s[pos + p.Length])))
                return p.Length;
        }
        return 0;
    }

    internal static bool IsKoreanSuffix(string suffix) => KoreanSuffixes.Contains(suffix);

    private static string KoUnit(string u) => u switch
    {
        "분" => "minutes",
        "시간" => "hours",
        "일" => "days",
        "주" or "주일" => "weeks",
        "개월" or "달" => "months",
        _ => u,
    };

    private static string KoWeekday(string d) => d switch
    {
        "월" => "monday",
        "화" => "tuesday",
        "수" => "wednesday",
        "목" => "thursday",
        "금" => "friday",
        "토" => "saturday",
        "일" => "sunday",
        _ => d,
    };

    private static string? FormatKoClock(string meridiem, int h, string minStr, bool half, bool forceAmPm, bool forceMins)
    {
        if (h is < 0 or > 23) return null;
        int? min = half ? 30 : (minStr.Length > 0 ? int.Parse(minStr) : null);
        if (min is < 0 or > 59) return null;
        string ampm = meridiem switch
        {
            "오전" or "아침" or "새벽" when h <= 12 => "am",
            "오후" or "저녁" or "밤" when h <= 12 => "pm",
            _ => "",
        };
        if (forceAmPm && ampm.Length == 0)
        {
            if (h == 0) { h = 12; ampm = "am"; }
            else if (h == 12) { ampm = "pm"; }
            else if (h >= 13) { h -= 12; ampm = "pm"; }
            else if (h <= 6) { ampm = "pm"; }
            else { ampm = "am"; }
        }
        if (min != null) return $"{h}:{min.Value:00}{ampm}";
        if (forceMins && ampm.Length == 0) return $"{h}:00";
        return $"{h}{ampm}";
    }

    private static string NormalizeKorean(string s)
    {
        // K1: numeric Korean dates (month-first, never European day-first).
        s = Regex.Replace(s, @"(\d{4})\s*년\s*(\d{1,2})\s*월\s*(\d{1,2})\s*일(?:부터|까지|에|은|는)?", m =>
        {
            int y = int.Parse(m.Groups[1].Value), mo = int.Parse(m.Groups[2].Value), d = int.Parse(m.Groups[3].Value);
            return y is >= 2000 and <= 2100 && mo is >= 1 and <= 12 && d is >= 1 and <= 31
                ? $" {y:0000}-{mo:00}-{d:00} "
                : m.Value;
        });
        s = Regex.Replace(s, @"(\d{1,2})\s*월\s*(\d{1,2})\s*일?\s*(?:~|-|–)\s*(\d{1,2})\s*일(?:까지)?", m =>
        {
            int mo = int.Parse(m.Groups[1].Value), d1 = int.Parse(m.Groups[2].Value), d2 = int.Parse(m.Groups[3].Value);
            return mo is >= 1 and <= 12 ? $" {KoMonths[mo - 1]} {d1}-{d2} " : m.Value;
        });
        s = Regex.Replace(s, @"(\d{1,2})\s*월\s*(\d{1,2})\s*일(?:부터|에서|까지|에|은|는)?", m =>
        {
            int mo = int.Parse(m.Groups[1].Value), d = int.Parse(m.Groups[2].Value);
            return mo is >= 1 and <= 12 && d is >= 1 and <= 31 ? $" {mo}/{d} " : m.Value;
        });
        s = Regex.Replace(s, @"(\d{4})\s*년\s*(\d{1,2})\s*월(?!\s*\d)(?:에|은|는|부터|까지)?", m =>
        {
            int y = int.Parse(m.Groups[1].Value), mo = int.Parse(m.Groups[2].Value);
            return y is >= 2000 and <= 2100 && mo is >= 1 and <= 12 ? $" in {KoMonths[mo - 1]} {y} " : m.Value;
        });
        s = Regex.Replace(s, @"(?<!\d)(\d{1,2})\s*월(?!\s*\d)(?:에|은|는)?", m =>
        {
            int mo = int.Parse(m.Groups[1].Value);
            return mo is >= 1 and <= 12 ? $" in {KoMonths[mo - 1]} " : m.Value;
        });

        // K2: relative Korean durations (before clock times so "시간" never matches "시").
        s = Regex.Replace(s, @"(?:지난|최근)\s*(\d{1,3})\s*(분|시간|일|주일|주|개월|달)(?:\s*동안|\s*간)?",
            m => $" last {int.Parse(m.Groups[1].Value)} {KoUnit(m.Groups[2].Value)} ");
        s = Regex.Replace(s, @"(\d{1,3})\s*(분|시간|일|주일|주|개월|달)\s*전(?:에)?",
            m => $" {int.Parse(m.Groups[1].Value)} {KoUnit(m.Groups[2].Value)} ago ");
        s = Regex.Replace(s, @"(?:지난|최근)\s*한\s*시간(?:\s*동안)?", " last 1 hour ");
        s = Regex.Replace(s, @"(?:지난|최근)\s*일주일(?:\s*동안)?", " past week ");
        s = Regex.Replace(s, @"(?:지난|최근)\s*한\s*달(?:\s*동안)?", " past month ");
        s = Regex.Replace(s, @"한\s*시간\s*전(?:에)?", " 1 hour ago ");
        s = Regex.Replace(s, @"두\s*시간\s*전(?:에)?", " 2 hours ago ");
        s = Regex.Replace(s, @"세\s*시간\s*전(?:에)?", " 3 hours ago ");
        s = Regex.Replace(s, @"하루\s*전(?:에)?", " 1 day ago ");
        s = Regex.Replace(s, @"이틀\s*전(?:에)?", " 2 days ago ");
        s = Regex.Replace(s, @"사흘\s*전(?:에)?", " 3 days ago ");
        s = Regex.Replace(s, @"일주일\s*전(?:에)?", " 1 week ago ");
        s = Regex.Replace(s, @"한\s*달\s*전(?:에)?", " 1 month ago ");

        // K3: clock time ranges, one-sided bounds, and single times.
        const string koClock = @"(?:(오전|오후|아침|새벽|저녁|밤)\s*)?(\d{1,2})\s*시(?!간)(?:\s*(\d{1,2})\s*분|\s*(반))?";
        s = Regex.Replace(s, koClock + @"\s*(?:부터|에서|~|-|–)\s*" + koClock + @"(?:\s*까지|\s*사이(?:에)?)?", m =>
        {
            string m1 = m.Groups[1].Value, m2 = m.Groups[5].Value;
            bool forceMins = m1.Length == 0 && m2.Length == 0;
            var t1 = FormatKoClock(m1, int.Parse(m.Groups[2].Value), m.Groups[3].Value, m.Groups[4].Success, false, forceMins);
            var t2 = FormatKoClock(m2, int.Parse(m.Groups[6].Value), m.Groups[7].Value, m.Groups[8].Success, false, forceMins);
            return t1 != null && t2 != null ? $" between {t1} and {t2} " : m.Value;
        });
        s = Regex.Replace(s, @"(\d{1,2}:\d{2})\s*(?:부터|에서|~|-|–)\s*(\d{1,2}:\d{2})(?:\s*까지|\s*사이(?:에)?)?",
            " between $1 and $2 ");
        s = Regex.Replace(s, koClock + @"\s*(?:이후|부터)(?:에|로)?", m =>
        {
            var t = FormatKoClock(m.Groups[1].Value, int.Parse(m.Groups[2].Value), m.Groups[3].Value, m.Groups[4].Success, true, false);
            return t != null ? $" after {t} " : m.Value;
        });
        s = Regex.Replace(s, @"(정오|자정)\s*(?:이후|부터)(?:에|로)?",
            m => m.Groups[1].Value == "정오" ? " after noon " : " after midnight ");
        s = Regex.Replace(s, koClock + @"\s*(?:이전|전|까지)(?:에)?", m =>
        {
            var t = FormatKoClock(m.Groups[1].Value, int.Parse(m.Groups[2].Value), m.Groups[3].Value, m.Groups[4].Success, true, false);
            return t != null ? $" before {t} " : m.Value;
        });
        s = Regex.Replace(s, @"(정오|자정)\s*(?:이전|전|까지)(?:에)?",
            m => m.Groups[1].Value == "정오" ? " before noon " : " before midnight ");
        s = Regex.Replace(s, koClock + @"(?:\s*(?:쯤|경|전후))?(?:에)?", m =>
        {
            var t = FormatKoClock(m.Groups[1].Value, int.Parse(m.Groups[2].Value), m.Groups[3].Value, m.Groups[4].Success, false, false);
            return t != null ? $" at {t} " : m.Value;
        });

        // K4: multi-word Korean label, date, and weekday phrases.
        s = Regex.Replace(s, @"(?:선\s*넘기|라인\s*크로싱|경계선\s*침범|선\s*침범)(?:이|가|은|는|을|를|도|만)?", " line-crossing ");
        s = Regex.Replace(s, @"(?:방치된\s*물건|방치\s*물건|놓고\s*간\s*물건|버려진\s*물건)(?:이|가|은|는|을|를|도|만)?", " object-left ");
        s = Regex.Replace(s, @"(?:사라진\s*물건|없어진\s*물건|도난\s*물건|가져간\s*물건)(?:이|가|은|는|을|를|도|만)?", " object-taken ");

        s = Regex.Replace(s, @"(?:지난|저번)\s*주말\s*부터", " since last weekend ");
        s = Regex.Replace(s, @"(?:지난|저번)\s*주\s*부터", " since last week ");
        s = Regex.Replace(s, @"(?:지난|저번)\s*달\s*부터", " since last month ");
        s = Regex.Replace(s, @"(?:지난|저번)\s*주말(?:에)?", " last weekend ");
        s = Regex.Replace(s, @"이번\s*주말(?:에)?", " this weekend ");
        s = Regex.Replace(s, @"(?:지난|저번)\s*주(?:에|의)?", " last week ");
        s = Regex.Replace(s, @"(?:이번\s*주|금주)(?:에|의)?", " this week ");
        s = Regex.Replace(s, @"(?:지난|저번)\s*달(?:에|의)?|전달(?:에|의)?", " last month ");
        s = Regex.Replace(s, @"(?:이번\s*달|이달)(?:에|의)?", " this month ");
        s = Regex.Replace(s, @"(?:어젯밤|어제\s*밤|지난\s*밤|간밤)(?:에)?", " last night ");
        s = Regex.Replace(s, @"오늘\s*밤(?:에)?", " tonight ");
        s = Regex.Replace(s, @"오늘\s*(?:아침|오전)(?:에)?", " this morning ");
        s = Regex.Replace(s, @"오늘\s*오후(?:에)?", " this afternoon ");
        s = Regex.Replace(s, @"오늘\s*저녁(?:에)?", " this evening ");
        s = Regex.Replace(s, @"어제\s*(?:아침|오전)(?:에)?", " yesterday morning ");
        s = Regex.Replace(s, @"어제\s*오후(?:에)?", " yesterday afternoon ");
        s = Regex.Replace(s, @"어제\s*저녁(?:에)?", " yesterday evening ");

        s = Regex.Replace(s, @"(?<![\uAC00-\uD7A3])(월|화|수|목|금|토|일)(?:요일)?\s*(?:~|-|–)\s*(월|화|수|목|금|토|일)(?:요일)?(?:까지|에)?",
            m => $" {KoWeekday(m.Groups[1].Value)}-{KoWeekday(m.Groups[2].Value)} ");
        s = Regex.Replace(s, @"(?:지난|저번)\s*(월|화|수|목|금|토|일)요일(?:에)?",
            m => $" last {KoWeekday(m.Groups[1].Value)} ");
        s = Regex.Replace(s, @"(?<![\uAC00-\uD7A3])(월|화|수|목|금|토|일)요일\s*(?:부터|이후(?:에)?)",
            m => $" since {KoWeekday(m.Groups[1].Value)} ");
        s = Regex.Replace(s, @"(?<![\uAC00-\uD7A3])(월|화|수|목|금|토|일)요일\s*(?:까지|이전(?:에)?|전(?:에)?)",
            m => $" before {KoWeekday(m.Groups[1].Value)} ");
        s = Regex.Replace(s, @"(오늘|어제)\s*(?:부터|이후(?:에)?)",
            m => m.Groups[1].Value == "오늘" ? " since today " : " since yesterday ");
        s = Regex.Replace(s, @"(오늘|어제)\s*(?:까지|이전(?:에)?|전(?:에)?)",
            m => m.Groups[1].Value == "오늘" ? " before today " : " before yesterday ");

        // K5: dictionary lookup with safe Korean particle stripping.
        s = Regex.Replace(s, @"[\p{L}\p{N}]+(?:['-][\p{L}\p{N}]+)*", m => TranslateKoToken(m.Value));

        // K6: reorder Korean postfix negation ("차량 제외" -> "without vehicle").
        var parts = s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();
        for (int i = 0; i < parts.Count; i++)
        {
            if (parts[i] != "__not__") continue;
            int end = i - 1;
            if (end >= 0 && parts[end] is "and" or "or") end--;
            int start = -1;
            int j = end;
            while (j >= 0 && EventSearch.LabelOf(parts[j]) != null)
            {
                start = j;
                if (j >= 2 && parts[j - 1] is "and" or "or" && EventSearch.LabelOf(parts[j - 2]) != null)
                    j -= 2;
                else
                    break;
            }
            if (start >= 0)
            {
                parts.RemoveAt(i);
                parts.Insert(start, "without");
            }
            else
            {
                // Not immediately after a label (e.g. "모자 없는 사람"): keep as Hangul so it never negates the following label.
                parts[i] = "없는";
            }
        }
        return " " + string.Join(" ", parts) + " ";
    }

    private static string TranslateKoToken(string tok)
    {
        // Exact match first so nouns ending in particle chars (e.g. "고양이") are never stripped.
        if (KoMap.TryGetValue(tok, out var exact)) return exact;
        if (!HasHangul(tok)) return tok;
        foreach (var p in KoParticlesGeneral)
        {
            if (tok.Length <= p.Length || !tok.EndsWith(p, StringComparison.Ordinal)) continue;
            var stem = tok[..^p.Length];
            if (stem.Length == 1 && !KoParticles1Char.Contains(p)) continue;
            if (!KoMap.TryGetValue(stem, out var en) || en.Length == 0 || en == "__not__") continue;
            return p switch
            {
                "들과" or "이랑" or "하고" or "과" or "와" or "랑" => en + " and",
                "이나" or "나" => en + " or",
                "부터" => "since " + en,
                "까지" => "until " + en,
                _ => en,
            };
        }
        return tok;
    }

    private static readonly Dictionary<string, string> KoMap = new(StringComparer.Ordinal)
    {
        // Person
        ["사람"] = "person", ["인물"] = "person", ["방문자"] = "visitor", ["손님"] = "guest",
        ["남자"] = "man", ["남성"] = "man", ["여자"] = "woman", ["여성"] = "woman",
        ["아이"] = "child", ["어린이"] = "child", ["애"] = "kid", ["학생"] = "person",
        ["누구"] = "someone", ["누군가"] = "someone", ["행인"] = "person", ["보행자"] = "person",
        // Vehicle
        ["차량"] = "vehicle", ["자동차"] = "car", ["차"] = "car", ["승용차"] = "car",
        ["트럭"] = "truck", ["화물차"] = "truck", ["버스"] = "vehicle", ["밴"] = "van",
        ["승합차"] = "van", ["택시"] = "vehicle", ["오토바이"] = "motorcycle", ["바이크"] = "motorcycle",
        ["자전거"] = "bike", ["스쿠터"] = "scooter", ["킥보드"] = "scooter",
        // Animal
        ["동물"] = "animal", ["반려동물"] = "pet", ["애완동물"] = "pet", ["야생동물"] = "wildlife",
        ["개"] = "dog", ["강아지"] = "dog", ["멍멍이"] = "dog",
        ["고양이"] = "cat", ["냥이"] = "cat", ["길고양이"] = "cat",
        ["새"] = "bird", ["비둘기"] = "bird", ["까치"] = "bird", ["까마귀"] = "bird",
        ["고라니"] = "animal", ["너구리"] = "raccoon", ["사슴"] = "deer",
        ["다람쥐"] = "squirrel", ["토끼"] = "rabbit", ["여우"] = "fox", ["멧돼지"] = "animal",
        // Other canonical labels
        ["택배"] = "package", ["소포"] = "package", ["배달"] = "delivery", ["배송"] = "delivery",
        ["상자"] = "package", ["박스"] = "package", ["우편물"] = "package",
        ["초인종"] = "doorbell", ["벨"] = "doorbell", ["도어벨"] = "doorbell", ["현관벨"] = "doorbell",
        ["움직임"] = "motion", ["모션"] = "motion", ["동작"] = "motion",
        ["울음"] = "crying", ["울음소리"] = "crying", ["아기울음"] = "crying",
        ["선넘기"] = "line-crossing", ["라인크로싱"] = "line-crossing",
        ["침입"] = "intrusion", ["침입자"] = "intruder", ["무단침입"] = "intrusion",
        ["배회"] = "loitering", ["서성임"] = "loitering", ["배회자"] = "loiterer",
        ["방치"] = "object-left", ["유기물"] = "object-left", ["방치물"] = "object-left",
        ["도난"] = "object-taken", ["분실"] = "object-taken",
        // Threat levels
        ["의심"] = "suspicious", ["의심스러운"] = "suspicious", ["수상한"] = "suspicious",
        ["이상한"] = "suspicious", ["특이한"] = "suspicious",
        ["위험"] = "dangerous", ["위험한"] = "dangerous", ["위협"] = "dangerous",
        ["긴급"] = "dangerous", ["경고"] = "dangerous",
        // Dates, times, weekdays (no ambiguous 1-char units like 주, 달, 월, 일, 분, 전)
        ["오늘"] = "today", ["어제"] = "yesterday",
        ["그제"] = "day before yesterday", ["그저께"] = "day before yesterday", ["엊그제"] = "day before yesterday",
        ["밤새"] = "overnight", ["밤사이"] = "overnight", ["하룻밤"] = "overnight",
        ["아침"] = "morning", ["오전"] = "morning", ["오후"] = "afternoon", ["낮"] = "afternoon",
        ["저녁"] = "evening", ["밤"] = "night", ["야간"] = "night",
        ["정오"] = "noon", ["자정"] = "midnight", ["주말"] = "weekend",
        ["월요일"] = "monday", ["화요일"] = "tuesday", ["수요일"] = "wednesday",
        ["목요일"] = "thursday", ["금요일"] = "friday", ["토요일"] = "saturday", ["일요일"] = "sunday",
        ["지난"] = "last", ["저번"] = "last", ["최근"] = "past", ["이번"] = "this",
        // Connectives & filler
        ["그리고"] = "and", ["및"] = "and", ["하고"] = "and", ["와"] = "and", ["과"] = "and",
        ["이랑"] = "and", ["랑"] = "and",
        ["또는"] = "or", ["혹은"] = "or", ["이나"] = "or", ["나"] = "or",
        ["보여줘"] = "", ["찾아줘"] = "", ["검색"] = "", ["이벤트"] = "", ["영상"] = "",
        ["클립"] = "", ["녹화"] = "", ["감지"] = "", ["감지된"] = "", ["촬영된"] = "",
        ["찍힌"] = "", ["나온"] = "", ["있었던"] = "", ["있던"] = "", ["카메라"] = "",
        ["에서"] = "", ["에"] = "", ["의"] = "", ["모두"] = "", ["전부"] = "",
        ["전체"] = "", ["최근에"] = "", ["방금"] = "",
        // Negators (reordered in K6)
        ["제외"] = "__not__", ["제외하고"] = "__not__", ["제외한"] = "__not__",
        ["빼고"] = "__not__", ["없이"] = "__not__", ["없는"] = "__not__",
        ["말고"] = "__not__", ["아닌"] = "__not__",
    };
}
