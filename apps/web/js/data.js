/* DriveSim – content: junction scenarios, quiz questions, road signs, UI strings.
 * Every rule here was checked against Transportstyrelsen, Polisen, Trafikverket
 * or the Trafikförordning (1998:1276). `src` shows the source in the game.
 * Classic script (no modules) so the game also works when opened from disk. */
(function (root) {
  'use strict';
  const T = (sv, en) => ({ sv, en });

  /* ------------------------------------------------------------------
   * 1. JUNCTION SCENARIOS
   * Board is 360x360. You always start at the bottom (arm S, heading north).
   * arms: which roads exist. signs: yield | stop | main (per arm).
   * lights: green | red (per arm). dir: straight | left | right.
   * answer = who may go first. order = full passing order (used for badges + animation).
   * ------------------------------------------------------------------ */
  const RA = 'M200,292 L200,241 A64 64 0 0 0 241,200 L300,200'; // enter from S, exit east
  const RC = 'M125,212 A64 64 0 0 0 241,200 L300,200';          // already circulating

  const SCENARIOS = [
    {
      id: 'h1', topic: 'hogerregel', arms: 'NESW',
      cars: [{ id: 'YOU', from: 'S', dir: 'straight' }, { id: 'A', from: 'E', dir: 'straight' }],
      answer: 'A', order: ['A', 'YOU'],
      exp: T('Bil A kommer från höger. Enligt högerregeln har du väjningsplikt mot fordon som närmar sig från höger.',
             'Car A comes from your right. Under the right-hand rule (högerregeln) you must give way to vehicles approaching from your right.'),
      src: 'Transportstyrelsen'
    },
    {
      id: 'h2', topic: 'hogerregel', arms: 'NESW',
      cars: [{ id: 'YOU', from: 'S', dir: 'straight' }, { id: 'A', from: 'W', dir: 'straight' }],
      answer: 'YOU', order: ['YOU', 'A'],
      exp: T('Bil A kommer från vänster. Du kommer från A:s höger – så det är A som har väjningsplikt. Du kör först.',
             `Car A comes from your left. You are on A's right, so A must give way. You go first.`),
      src: 'Transportstyrelsen'
    },
    {
      id: 'h3', topic: 'hogerregel', arms: 'NESW',
      cars: [{ id: 'YOU', from: 'S', dir: 'left' }, { id: 'A', from: 'N', dir: 'straight' }],
      answer: 'A', order: ['A', 'YOU'],
      exp: T('Den som svänger vänster ska lämna företräde åt mötande trafik. Bil A kör rakt fram och går först.',
             'A driver turning left must give way to oncoming traffic. Car A is going straight and goes first.'),
      src: 'Transportstyrelsen'
    },
    {
      id: 'h4', topic: 'hogerregel', arms: 'NESW',
      cars: [{ id: 'YOU', from: 'S', dir: 'straight' }, { id: 'A', from: 'N', dir: 'left' }],
      answer: 'YOU', order: ['YOU', 'A'],
      exp: T('Bil A svänger vänster och måste släppa fram mötande trafik – alltså dig. Du kör först.',
             'Car A is turning left and must let oncoming traffic through – that is you. You go first.'),
      src: 'Transportstyrelsen'
    },
    {
      id: 'h5', topic: 'hogerregel', arms: 'NESW',
      cars: [{ id: 'YOU', from: 'S', dir: 'straight' }, { id: 'A', from: 'E', dir: 'straight' }, { id: 'B', from: 'W', dir: 'straight' }],
      answer: 'A', order: ['A', 'YOU', 'B'],
      exp: T('Kedjan: A har ingen från höger och kör först. Du har A från höger och väntar. B har dig från höger och väntar längst.',
             'The chain: A has nobody on its right, so A goes first. You have A on your right, so you wait. B has you on its right, so B waits longest.'),
      src: 'Transportstyrelsen'
    },
    {
      id: 'h6', topic: 'hogerregel', arms: 'ESW',
      cars: [{ id: 'YOU', from: 'S', dir: 'left' }, { id: 'A', from: 'E', dir: 'straight' }, { id: 'B', from: 'W', dir: 'straight' }],
      answer: 'A', order: ['A', 'YOU', 'B'],
      exp: T('Trevägskorsning utan skyltar: högerregeln gäller. A kommer från din höger och går först. Du går före B, som har dig från höger.',
             'T-junction with no signs: the right-hand rule applies. A comes from your right and goes first. You go before B, who has you on their right.'),
      src: 'Transportstyrelsen'
    },
    {
      id: 's1', topic: 'vajning', arms: 'NESW',
      signs: { N: 'main', S: 'main', E: 'yield', W: 'yield' },
      cars: [{ id: 'YOU', from: 'S', dir: 'straight' }, { id: 'A', from: 'E', dir: 'straight' }],
      answer: 'YOU', order: ['YOU', 'A'],
      exp: T('Du kör på huvudled. Bil A har väjningsplikt-skylt, så skylten gäller framför högerregeln – även om A kommer från höger.',
             'You are on the main road (huvudled). Car A faces a give-way sign, and the sign overrides the right-hand rule – even though A comes from your right.'),
      src: 'Trafiko / Transportstyrelsen'
    },
    {
      id: 's2', topic: 'vajning', arms: 'NESW',
      signs: { E: 'main', W: 'main', S: 'yield', N: 'yield' },
      cars: [{ id: 'YOU', from: 'S', dir: 'straight' }, { id: 'A', from: 'W', dir: 'straight' }],
      answer: 'A', order: ['A', 'YOU'],
      exp: T('Du har väjningsplikt-skylt och A kör på huvudleden. A går först – trots att A kommer från vänster.',
             'You have a give-way sign and A is on the main road. A goes first – even though A comes from your left.'),
      src: 'Transportstyrelsen'
    },
    {
      id: 's3', topic: 'vajning', arms: 'NESW',
      signs: { E: 'main', W: 'main', S: 'stop', N: 'stop' },
      cars: [{ id: 'YOU', from: 'S', dir: 'straight' }, { id: 'A', from: 'E', dir: 'straight' }],
      answer: 'A', order: ['A', 'YOU'],
      exp: T('Stopplikt: du ska stanna helt före korsningen och sedan väja för trafiken på huvudleden. A går först.',
             'Stop sign: you must come to a complete stop before the junction and then give way to traffic on the main road. A goes first.'),
      src: 'Transportstyrelsen'
    },
    {
      id: 's4', topic: 'vajning', arms: 'NESW',
      signs: { N: 'main', S: 'main', E: 'yield', W: 'yield' },
      cars: [{ id: 'YOU', from: 'S', dir: 'left' }, { id: 'A', from: 'N', dir: 'straight' }],
      answer: 'A', order: ['A', 'YOU'],
      exp: T('Även på huvudled har den som svänger vänster väjningsplikt mot mötande trafik. A kör rakt fram och går först.',
             'Even on a main road, a driver turning left must give way to oncoming traffic. A goes straight and goes first.'),
      src: 'Transportstyrelsen'
    },
    {
      id: 'sig1', topic: 'signal', arms: 'NESW',
      lights: { S: 'green', N: 'green', E: 'red', W: 'red' },
      cars: [{ id: 'YOU', from: 'S', dir: 'left' }, { id: 'A', from: 'N', dir: 'straight' }],
      answer: 'A', order: ['A', 'YOU'],
      exp: T('Grönt ljus ger dig rätt att köra, men vänstersvängande ska ändå släppa fram mötande trafik som har grönt. A går först.',
             'A green light lets you go, but a left-turning driver must still let oncoming traffic with a green light through. A goes first.'),
      src: 'Transportstyrelsen'
    },
    {
      id: 'ped1', topic: 'overgang', arms: 'NS', zebra: ['S'],
      cars: [{ id: 'YOU', from: 'S', dir: 'straight' }],
      peds: [{ id: 'P', x: 124, y: 248, path: 'M124,248 L246,248' }],
      answer: 'P', order: ['P', 'YOU'],
      exp: T('Vid ett obevakat övergångsställe har du väjningsplikt mot gående som gått ut på – eller just ska gå ut på – övergångsstället. Släpp fram och anpassa farten så du inte behöver stanna på själva övergångsstället.',
             'At an unsignalled pedestrian crossing you must give way to pedestrians who are on – or about to step onto – the crossing. Let them pass and adjust your speed so you never have to stop on the crossing.'),
      src: 'Transportstyrelsen'
    },
    {
      id: 'r1', topic: 'rondell', type: 'round', arms: 'NESW',
      signs: { S: 'yield', N: 'yield', E: 'yield', W: 'yield' },
      cars: [
        { id: 'YOU', x: 200, y: 292, rot: 0, path: RA },
        { id: 'A', x: 125, y: 212, rot: 150, path: RC }
      ],
      answer: 'A', order: ['A', 'YOU'],
      exp: T('I en cirkulationsplats kör man motsols. Den som ska in har väjningsplikt mot fordon som redan är i cirkulationen. A är redan inne – A går först.',
             'Traffic in a Swedish roundabout runs counter-clockwise. Anyone entering must give way to vehicles already circulating. A is already inside – A goes first.'),
      src: 'Transportstyrelsen'
    },
    {
      id: 'r2', topic: 'rondell', type: 'round', arms: 'NESW',
      signs: { S: 'yield', N: 'yield', E: 'yield', W: 'yield' },
      cars: [
        { id: 'YOU', x: 125, y: 212, rot: 150, path: RC },
        { id: 'B', x: 200, y: 292, rot: 0, path: RA }
      ],
      answer: 'YOU', order: ['YOU', 'B'],
      exp: T('Du är redan i cirkulationen, så du har företräde. B ska in och måste väja för dig.',
             'You are already inside the roundabout, so you have priority. B is entering and must give way to you.'),
      src: 'Transportstyrelsen'
    }
  ];

  /* ------------------------------------------------------------------
   * 2. RULE QUIZ  (opts[correct] is the right answer; order is shuffled in-game)
   * ------------------------------------------------------------------ */
  const Q = (id, topic, q, opts, correct, exp, src) => ({ id, topic, q, opts, correct, exp, src });

  const QUESTIONS = [
    Q('alk1', 'alkohol',
      T('Vad är gränsen för rattfylleri i Sverige?', 'What is the drink-driving limit in Sweden?'),
      [T('0,0 promille', '0.0 per mille'), T('0,2 promille', '0.2 per mille'), T('0,5 promille', '0.5 per mille'), T('1,0 promille', '1.0 per mille')], 1,
      T('Gränsen är 0,2 promille i blodet (ungefär 0,10 mg/l utandningsluft). Redan där är det brott.',
        'The limit is 0.2 per mille in the blood (about 0.10 mg/l of breath). That is already a crime.'),
      'Polisen / Transportstyrelsen'),
    Q('alk2', 'alkohol',
      T('Från vilken nivå döms rattfylleri normalt som grovt?', 'From what level is drink-driving normally judged "grovt" (aggravated)?'),
      [T('0,5 promille', '0.5 per mille'), T('0,8 promille', '0.8 per mille'), T('1,0 promille', '1.0 per mille'), T('1,5 promille', '1.5 per mille')], 2,
      T('Gränsen för grovt rattfylleri är 1,0 promille (0,50 mg/l utandningsluft). Även lägre nivåer kan bli grova om körningen var farlig.',
        'The aggravated limit is 1.0 per mille (0.50 mg/l of breath). Lower levels can also count as aggravated if the driving was dangerous.'),
      'Polisen'),
    Q('dack1', 'dack',
      T('När måste en personbil ha vinterdäck?', 'When must a passenger car have winter tyres?'),
      [T('Alltid 1 november–30 april', 'Always, 1 November – 30 April'),
       T('1 december–31 mars, om det är vinterväglag', '1 December – 31 March, if winter road conditions apply'),
       T('1 december–31 mars, oavsett väglag', '1 December – 31 March, whatever the conditions'),
       T('Bara när det snöar', 'Only when it is snowing')], 1,
      T('Kravet gäller 1 december–31 mars när det råder vinterväglag (snö, is, snömodd eller frost på vägen).',
        'The requirement applies 1 December – 31 March when winter road conditions exist (snow, ice, slush or frost on the road).'),
      'Transportstyrelsen / Polisen'),
    Q('dack2', 'dack',
      T('Vilket är minsta mönsterdjup för vinterdäck på en personbil?', 'What is the minimum tread depth for winter tyres on a passenger car?'),
      [T('1,6 mm', '1.6 mm'), T('3 mm', '3 mm'), T('4 mm', '4 mm'), T('5 mm', '5 mm')], 1,
      T('Vinterdäck på personbil ska ha minst 3 mm mönsterdjup. (Tunga fordon: 5 mm.) Många däck tappar grepp redan innan dess.',
        'Winter tyres on a passenger car need at least 3 mm of tread. (Heavy vehicles: 5 mm.) Many tyres lose grip well before that.'),
      'Trafikverket / Transportstyrelsen'),
    Q('dack3', 'dack',
      T('När får du använda dubbdäck, oavsett väglag?', 'When may you use studded tyres regardless of road conditions?'),
      [T('1 oktober–15 april', '1 October – 15 April'), T('1 november–31 mars', '1 November – 31 March'),
       T('1 december–15 mars', '1 December – 15 March'), T('Hela året', 'All year')], 0,
      T('Dubbdäck är tillåtna 1 oktober–15 april, och även andra tider om det är eller väntas bli vinterväglag.',
        'Studded tyres are allowed 1 October – 15 April, and at other times if winter conditions exist or are expected.'),
      'Polisen / Trafikverket'),
    Q('dack4', 'dack',
      T('Vilken symbol måste dubbfria vinterdäck ha sedan 1 december 2024?', 'Which symbol must non-studded winter tyres carry since 1 December 2024?'),
      [T('Bara M+S', 'Just M+S'), T('Alptopp/snöflinga (3PMSF)', 'Three-Peak Mountain Snowflake (3PMSF)'),
       T('Sommarsymbolen (sol)', 'The summer symbol (sun)'), T('Ingen särskild märkning', 'No particular marking')], 1,
      T('Dubbfria däck ska vara märkta med alptopp/snöflinga för att räknas som vinterdäck.',
        'Non-studded tyres must carry the mountain/snowflake symbol to count as winter tyres.'),
      'Transportstyrelsen'),
    Q('mob1', 'mobil',
      T('Vad gäller för mobilen när du kör bil?', 'What are the rules for your phone while driving?'),
      [T('Helt förbjuden, även handsfree', 'Completely banned, even hands-free'),
       T('Du får inte hålla den i handen – handsfree går bra om det inte stör körningen', 'You may not hold it in your hand – hands-free is fine if it does not affect your driving'),
       T('Tillåten om du har en hand på ratten', 'Allowed if you keep one hand on the wheel'),
       T('Tillåten under 30 km/h', 'Allowed under 30 km/h')], 1,
      T('Sedan 1 februari 2018 får du inte hålla mobilen eller annan kommunikationsutrustning i handen under färd.',
        'Since 1 February 2018 you may not hold a phone or other communication equipment in your hand while driving.'),
      'Transportstyrelsen / Polisen'),
    Q('mob2', 'mobil',
      T('Du håller mobilen i handen bara för att titta på GPS-kartan. Är det okej?', 'You hold your phone only to look at the GPS map. Is that allowed?'),
      [T('Ja, det är ju bara en karta', 'Yes, it is just a map'),
       T('Nej – du får inte hålla utrustningen i handen. Använd en hållare', 'No – you may not hold the equipment in your hand. Use a mount'),
       T('Ja, i rullande kö', 'Yes, in slow-moving traffic'),
       T('Ja, under 50 km/h', 'Yes, under 50 km/h')], 1,
      T('Även GPS räknas som kommunikationsutrustning. Förbudet gäller att hålla den i handen, oavsett syfte.',
        'GPS counts as communication equipment too. The ban is on holding it in your hand, whatever the purpose.'),
      'Polisen'),
    Q('par1', 'parkering',
      T('Hur nära en korsning får du stanna eller parkera?', 'How close to a junction may you stop or park?'),
      [T('Minst 5 meter', 'At least 5 m'),
       T('Minst 10 meter från den korsande körbanans närmaste ytterkant', 'At least 10 m from the nearest edge of the crossing roadway'),
       T('Minst 20 meter', 'At least 20 m'),
       T('Inga regler utan skylt', 'No rule without a sign')], 1,
      T('Du får inte stanna eller parkera i en korsning eller närmare än 10 meter från den korsande körbanan. Ingen skylt behövs.',
        'You may not stop or park in a junction or closer than 10 m to the crossing roadway. No sign is needed.'),
      'Transportstyrelsen'),
    Q('par2', 'parkering',
      T('Vad gäller före ett övergångsställe?', 'What applies before a pedestrian crossing?'),
      [T('Du får inte stanna eller parkera på det eller närmare än 10 m före', 'You may not stop or park on it or closer than 10 m before it'),
       T('Bara själva övergångsstället är förbjudet', 'Only the crossing itself is off-limits'),
       T('Förbud inom 3 meter', 'Off-limits within 3 m'),
       T('Inga regler om du blinkar', 'No rule if you use your hazard lights')], 0,
      T('Stannande och parkering är förbjudet på ett övergångsställe och närmare än 10 meter före det.',
        'Stopping and parking is banned on a crossing and within 10 m before it.'),
      'Transportstyrelsen'),
    Q('par3', 'parkering',
      T('Du får inte parkera inom ___ från en plankorsning (järnvägskorsning).', 'You may not park within ___ of a level crossing (railway crossing).'),
      [T('10 meter', '10 m'), T('20 meter', '20 m'), T('30 meter', '30 m'), T('50 meter', '50 m')], 2,
      T('Parkering är förbjuden inom 30 meter från en plankorsning. Stanna eller parkera i själva korsningen är förbjudet.',
        'Parking is banned within 30 m of a level crossing. Stopping or parking on the crossing itself is banned.'),
      'Transportstyrelsen'),
    Q('par4', 'parkering',
      T('Får du parkera med ett hjul på en cykelbana eller gångbana?', 'May you park with one wheel on a cycle path or footpath?'),
      [T('Ja, om det bara är ett hjul', 'Yes, if it is only one wheel'), T('Nej – inte med något hjul', 'No – not with any wheel'),
       T('Ja, på kvällen', 'Yes, in the evening'), T('Ja, om du blinkar', 'Yes, with hazard lights on')], 1,
      T('Du får inte stanna eller parkera (med något hjul) på en cykelbana, ett cykelfält eller en gångbana.',
        'You may not stop or park (with any wheel) on a cycle path, cycle lane or footpath.'),
      'Transportstyrelsen'),
    Q('hr1', 'hogerregel',
      T('Gäller högerregeln på en parkeringsplats?', 'Does the right-hand rule apply in a car park?'),
      [T('Ja – den gäller överallt, även på öppna platser', 'Yes – it applies everywhere, including open areas'),
       T('Nej, bara på vanliga vägar', 'No, only on ordinary roads'),
       T('Bara om det finns skylt', 'Only if there is a sign'),
       T('Bara på natten', 'Only at night')], 0,
      T('Högerregeln gäller överallt – i trevägskorsningar, på parkeringsplatser, andra öppna platser och till och med i terräng.',
        'The right-hand rule applies everywhere – in T-junctions, car parks, other open areas and even off-road.'),
      'Transportstyrelsen'),
    Q('hr2', 'hogerregel',
      T('Var gäller INTE högerregeln?', 'Where does the right-hand rule NOT apply?'),
      [T('I en trevägskorsning utan skyltar', 'At a T-junction with no signs'), T('På en parkeringsplats', 'In a car park'),
       T('I en cirkulationsplats', 'In a roundabout'), T('På en villagata utan skyltar', 'On a residential street with no signs')], 2,
      T('Högerregeln gäller inte där det finns trafikljus, väjnings-/stoppskylt, i cirkulationsplatser, på huvudled eller vid infart/accelerationsfält.',
        'It does not apply where there are traffic lights, give-way/stop signs, in roundabouts, on a main road or at slip roads.'),
      'Trafiko / Transportstyrelsen'),
    Q('rb1', 'rondell',
      T('Åt vilket håll kör man i en svensk cirkulationsplats?', 'Which way does traffic go in a Swedish roundabout?'),
      [T('Medsols (som en klocka)', 'Clockwise'), T('Motsols', 'Counter-clockwise'),
       T('Det är valfritt', 'It is optional'), T('Beror på skylten', 'Depends on the sign')], 1,
      T('Man kör motsols runt rondellen (ytan i mitten). Själva vägen runt kallas cirkulation.',
        'You drive counter-clockwise around the island. The road around it is the circulation.'),
      'Transportstyrelsen'),
    Q('rb2', 'rondell',
      T('Du ska köra in i en cirkulationsplats. Vem har företräde?', 'You are about to enter a roundabout. Who has priority?'),
      [T('Den som kommer från höger', 'Whoever is coming from the right'),
       T('Fordon som redan är i cirkulationen', 'Vehicles already in the circulation'),
       T('Den som kommer först till skylten', 'Whoever reaches the sign first'),
       T('Den största bilen', 'The biggest car')], 1,
      T('Fordon som ska in har väjningsplikt mot fordon i cirkulationen. Sänk farten i god tid eller stanna.',
        'Entering vehicles give way to vehicles in the circulation. Slow down in good time or stop.'),
      'Transportstyrelsen'),
    Q('rb3', 'rondell',
      T('När ska du blinka höger i en cirkulationsplats?', 'When should you signal right in a roundabout?'),
      [T('När du kör in', 'When you enter'), T('I god tid innan du lämnar cirkulationen', 'In good time before you leave the roundabout'),
       T('Aldrig', 'Never'), T('Hela vägen runt', 'All the way round')], 1,
      T('Blinka höger i god tid innan din avfart – inte så tidigt att någon missförstår vilken utfart du tar.',
        'Signal right in good time before your exit – but not so early that others misread which exit you are taking.'),
      'Vi Bilägare'),
    Q('vp1', 'vajning',
      T('Vad innebär väjningsplikt?', 'What does "väjningsplikt" (duty to give way) mean?'),
      [T('Du måste alltid stanna helt', 'You must always stop completely'),
       T('Sänk farten eller stanna i god tid och kör bara om det går utan fara eller hinder', 'Slow down or stop in good time and only proceed if it causes no danger or obstruction'),
       T('Du har företräde men ska ta hänsyn', 'You have priority but should be considerate'),
       T('Du kör först om du har bråttom', 'You go first if you are in a hurry')], 1,
      T('Väjningsplikt: i god tid sänka hastigheten eller stanna – och köra vidare endast om det kan ske utan fara eller hinder.',
        'Giving way: slow down or stop in good time – and go on only if that can be done without danger or hindrance.'),
      'Transportstyrelsen'),
    Q('gf1', 'overgang',
      T('Hur fort får du köra i ett gångfartsområde eller på en gågata?', 'How fast may you drive in a pedestrian-speed zone or on a pedestrian street?'),
      [T('Exakt 10 km/h', 'Exactly 10 km/h'), T('Högst gångfart – och du väjer för gående', 'Walking pace at most – and you give way to pedestrians'),
       T('30 km/h', '30 km/h'), T('Skyltad hastighet', 'The posted speed')], 1,
      T('Högsta hastighet är gångfart, du får inte parkera, och du har väjningsplikt mot gående.',
        'The limit is walking pace, you may not park, and you must give way to pedestrians.'),
      'Transportstyrelsen'),
    Q('ov1', 'overgang',
      T('En fotgängare ska gå ut på ett obevakat övergångsställe. Vad gäller?', 'A pedestrian is about to step onto an unsignalled crossing. What applies?'),
      [T('Fotgängaren ska vänta tills det är fritt', 'The pedestrian must wait until it is clear'),
       T('Du har väjningsplikt och ska släppa fram fotgängaren', 'You must give way and let the pedestrian cross'),
       T('Den som kommer först går först', 'First come, first served'),
       T('Det beror på bilens fart', 'It depends on your speed')], 1,
      T('Vid obevakade övergångsställen har fordonsförare väjningsplikt mot gående som gått ut på eller just ska gå ut på övergångsstället.',
        'At unsignalled crossings drivers must give way to pedestrians who are on – or about to step onto – the crossing.'),
      'Transportstyrelsen'),
    Q('ov2', 'overgang',
      T('En cyklist cyklar (sitter kvar på cykeln) ut på ett vanligt obevakat övergångsställe. Har du väjningsplikt?', 'A cyclist rides (stays on the bike) onto an ordinary unsignalled pedestrian crossing. Must you give way?'),
      [T('Ja, alltid', 'Yes, always'), T('Nej – bilister har ingen väjningsplikt mot den som cyklar där', 'No – drivers have no duty to give way to someone cycling there'),
       T('Bara på natten', 'Only at night'), T('Bara i tätort', 'Only in built-up areas')], 1,
      T('Den som cyklar över har själv väjningsplikt. Leder cyklisten cykeln gäller reglerna för gående. Ta ändå alltid hänsyn!',
        'The cyclist has to give way themselves. If they walk the bike across, the pedestrian rules apply. Always take care anyway!'),
      'Transportstyrelsen'),
    Q('ov3', 'overgang',
      T('Vad gäller vid en cykelöverfart (med skylt)?', 'What applies at a cycle crossing (cykelöverfart, with a sign)?'),
      [T('Cyklisten väjer alltid', 'The cyclist always gives way'),
       T('Du i bil har väjningsplikt mot cyklande som är på eller just ska ut på överfarten', 'As a driver you must give way to cyclists on or about to enter the crossing'),
       T('Högerregeln gäller', 'The right-hand rule applies'), T('Den som är snabbast går först', 'Whoever is fastest goes first')], 1,
      T('Vid en cykelöverfart har fordonsförare väjningsplikt mot cyklande och förare av moped klass II.',
        'At a cycle crossing drivers must give way to cyclists and class II moped riders.'),
      'Transportstyrelsen'),
    Q('ut1', 'utryckning',
      T('En ambulans med blåljus och sirener kommer bakom dig i en 50-sträcka. Vad gör du?', 'An ambulance with blue lights and siren comes up behind you on a 50 km/h road. What do you do?'),
      [T('Ökar farten över 50 för att komma undan', 'Speed up over 50 to get out of the way'),
       T('Lämnar fri väg på ett lämpligt ställe, stannar vid behov – utan att ta onödiga risker', 'Give way at a suitable spot, stop if necessary – without taking unnecessary risks'),
       T('Stannar direkt mitt i vägen', 'Stop immediately in the middle of the road'),
       T('Kör mot rött för att släppa fram den', 'Run a red light to let it through')], 1,
      T('Du ska lämna fri väg och stanna om det behövs – men du får inte köra för fort eller ta onödiga risker.',
        'You must give way and stop if necessary – but you may not speed or take needless risks.'),
      'Trafikförordningen / Vi Bilägare'),
    Q('sg1', 'signal',
      T('Trafiksignalen visar grönt, men det står en väjningspliktsskylt vid samma plats. Vad gäller?', 'The light is green, but there is also a give-way sign at the same spot. Which applies?'),
      [T('Skylten', 'The sign'), T('Trafiksignalen', 'The traffic light'), T('Högerregeln', 'The right-hand rule'), T('Den som är först', 'Whoever is first')], 1,
      T('En anvisning genom fast sken i en trafiksignal gäller framför stopplikt eller väjningsplikt på ett vägmärke.',
        'A steady traffic-light signal overrides a stop or give-way sign.'),
      'Trafikförordningen'),
    Q('sg2', 'signal',
      T('En polis vinkar fram dig trots rött ljus. Vad gäller?', 'A police officer waves you on despite a red light. What applies?'),
      [T('Rött ljus', 'The red light'), T('Polisens tecken', `The officer's signal`), T('Du väntar tills det blir grönt', 'You wait for green'), T('Det beror på bilmärket', 'It depends on the car')], 1,
      T('En anvisning som avviker från en trafikregel gäller framför regeln – polisens tecken går före signaler och skyltar.',
        'An instruction that departs from a traffic rule overrides the rule – a police signal comes before lights and signs.'),
      'Trafikförordningen'),
    Q('hs1', 'hastighet',
      T('Skyltad hastighet är 70 km/h, men det är tät dimma. Vad gäller?', 'The posted limit is 70 km/h, but there is thick fog. What applies?'),
      [T('Du får köra 70 – det är ju skyltat', 'You may drive 70 – it is posted'),
       T('Du ska anpassa farten efter siktförhållandena – skylten är ett tak, inte ett mål', 'Adapt your speed to the visibility – the sign is a ceiling, not a target'),
       T('Du måste köra exakt 50', 'You must drive exactly 50'),
       T('Du måste stanna', 'You must stop')], 1,
      T('Hastigheten ska anpassas till vad trafiksäkerheten kräver – väg, väder, sikt och trafik. Aldrig högre än skyltat.',
        'Speed must be adapted to what road safety requires – road, weather, visibility and traffic. Never above the posted limit.'),
      'Transportstyrelsen')
  ];

  /* ------------------------------------------------------------------
   * 3. ROAD SIGNS (drawn as SVG in board.js by id)
   * ------------------------------------------------------------------ */
  const SIGNS = [
    { id: 'yield', topic: 'vagmarken', meaning: T('Väjningsplikt', 'Give way (väjningsplikt)'),
      exp: T('Sänk farten i god tid eller stanna, och släpp fram fordon på den korsande vägen.', 'Slow down or stop in good time and let vehicles on the crossing road go first.'), src: 'Transportstyrelsen' },
    { id: 'stop', topic: 'vagmarken', meaning: T('Stopplikt', 'Stop (stopplikt)'),
      exp: T('Stanna helt före korsningen. Sedan väjer du för trafiken på den korsande vägen.', 'Come to a complete stop before the junction, then give way to traffic on the crossing road.'), src: 'Transportstyrelsen' },
    { id: 'main', topic: 'vagmarken', meaning: T('Huvudled', 'Priority road (huvudled)'),
      exp: T('Du har företräde mot fordon som kommer från anslutande vägar. Högerregeln gäller inte på huvudleden.', 'You have priority over vehicles joining from side roads. The right-hand rule does not apply on the main road.'), src: 'Trafiko' },
    { id: 'speed50', topic: 'vagmarken', meaning: T('Högsta tillåtna hastighet 50 km/h', 'Maximum speed 50 km/h'),
      exp: T('Skyltad hastighet är det högsta du får köra – anpassa alltid efter förhållandena.', 'The posted speed is the most you may drive – always adapt to conditions.'), src: 'Transportstyrelsen' },
    { id: 'nostop', topic: 'vagmarken', meaning: T('Förbud att stanna och parkera', 'No stopping or parking'),
      exp: T('Varken stannande eller parkering är tillåtet – korsad blå ring med rött.', 'Neither stopping nor parking is allowed – the crossed blue disc with a red ring.'), src: 'Transportstyrelsen' },
    { id: 'noparking', topic: 'vagmarken', meaning: T('Förbud att parkera', 'No parking'),
      exp: T('Du får inte parkera, men korta stopp (t.ex. av- och påstigning) är tillåtna. Ett snedstreck = parkering, två = även stannande.', 'You may not park, but brief stops (e.g. dropping off passengers) are allowed. One stripe = parking, two = stopping too.'), src: 'Transportstyrelsen' },
    { id: 'noentry', topic: 'vagmarken', meaning: T('Förbud mot infart med fordon', 'No entry for vehicles'),
      exp: T('Rött med vitt streck: du får inte köra in från den här sidan.', 'Red with a white bar: you may not drive in from this side.'), src: 'Transportstyrelsen' },
    { id: 'novehicles', topic: 'vagmarken', meaning: T('Förbud mot trafik med fordon (båda riktningarna)', 'No vehicles in either direction'),
      exp: T('Röd ring med vit mitt: fordonstrafik är förbjuden åt båda håll.', 'Red ring with a white centre: no vehicle traffic either way.'), src: 'Transportstyrelsen' },
    { id: 'roundabout', topic: 'vagmarken', meaning: T('Cirkulationsplats', 'Roundabout (cirkulationsplats)'),
      exp: T('Kör motsols och väj för fordon som redan är i cirkulationen.', 'Drive counter-clockwise and give way to vehicles already in the circulation.'), src: 'Transportstyrelsen' },
    { id: 'crossing', topic: 'vagmarken', meaning: T('Övergångsställe', 'Pedestrian crossing (övergångsställe)'),
      exp: T('Gående har företräde när de gått ut på eller just ska gå ut på övergångsstället.', 'Pedestrians have priority once on – or about to step onto – the crossing.'), src: 'Transportstyrelsen' }
  ];

  /* ------------------------------------------------------------------
   * 4. UI STRINGS
   * ------------------------------------------------------------------ */
  const UI = {
    sub: T('Lär dig svenska trafikregler – genom att spela.', 'Learn Swedish traffic rules – by playing.'),
    tag: T('Korta rundor. Direkt feedback. Ett steg i taget.', 'Short rounds. Instant feedback. One step at a time.'),
    level: T('Nivå', 'Level'), xp: T('XP', 'XP'),
    best: T('Bäst', 'Best'),
    play: T('Spela', 'Play'),
    modes: {
      exam: { name: T('Provläge', 'Practice test'), desc: T('65 frågor · 50 minuter · godkänt 52. Som det riktiga teoriprovet.', '65 questions · 50 minutes · pass mark 52. Like the real theory test.'), icon: '🎓' },
      cross: { name: T('Korsningsutmaningen', 'Intersection Challenge'), desc: T('Titta på korsningen. Vem får köra först?', 'Look at the junction. Who goes first?'), icon: '🚦' },
      quiz: { name: T('Regelquiz', 'Rule Quiz'), desc: T('Fart, parkering, alkohol, däck, mobil…', 'Speed, parking, alcohol, tyres, phone…'), icon: '❓' },
      signs: { name: T('Vägmärken', 'Road Signs'), desc: T('Vad betyder skylten?', 'What does the sign mean?'), icon: '🛑' }
    },
    weak: T('Träna mer på', 'Practise more'),
    menu: T('Meny', 'Menu'), pts: T('poäng', 'pts'),
    next: T('Nästa', 'Next'), finish: T('Se resultat', 'See result'),
    scenario: T('Korsning', 'Junction'), question: T('Fråga', 'Question'), sign: T('Skylt', 'Sign'),
    whoFirst: T('Vem får passera först?', 'Who may go first?'),
    signQ: T('Vad betyder den här skylten?', 'What does this sign mean?'),
    you: T('Du', 'You'), car: T('Bil', 'Car'), ped: T('Fotgängaren', 'The pedestrian'),
    source: T('Källa', 'Source'),
    ok: [T('Rätt!', 'Correct!'), T('Bra jobbat!', 'Nice one!'), T('Exakt!', 'Exactly!')],
    bad: [T('Inte riktigt.', 'Not quite.'), T('Nära – läs regeln.', 'Close – read the rule.'), T('Klurig! Här är regeln.', 'Tricky! Here is the rule.')],
    replay: T('↻ Spela upp igen', '↻ Replay'),
    result: T('Resultat', 'Result'), correct: T('rätt', 'correct'),
    bestStreak: T('Bästa svit', 'Best streak'), earned: T('Poäng', 'Points'),
    again: T('Spela igen', 'Play again'), back: T('Till menyn', 'Back to menu'),
    missed: T('Du missade', 'You missed'),
    keys: T('Tips: tryck 1–4 för att svara, Enter för nästa.', 'Tip: press 1–4 to answer, Enter for next.'),
    legend: {
      yield: T('Triangel = väjningsplikt', 'Triangle = give way'),
      stop: T('STOP = stopplikt', 'STOP = stop sign'),
      main: T('Gul romb = huvudled', 'Yellow diamond = main road'),
      light: T('Trafikljus vid varje infart', 'Traffic lights at each approach'),
      none: T('Inga skyltar – högerregeln gäller', 'No signs – the right-hand rule applies')
    },
    disclaimer: T('Övningsspel – inte en officiell källa. Kontrollera alltid aktuella regler hos Transportstyrelsen.',
                  'A practice game – not an official source. Always check current rules with Transportstyrelsen.'),
    boardAlt: T('Korsning sedd uppifrån. Du är den blå bilen längst ner.', 'Junction seen from above. You are the blue car at the bottom.'),
    youShort: T('DU', 'YOU'),
    settings: T('Inställningar', 'Settings'),
    language: T('Språk', 'Language'),
    languageHint: T('Hela appen byter språk: menyer, frågor, svar och förklaringar.', 'The whole app changes language: menus, questions, answers and explanations.'),
    comingSoon: T('Kommer snart', 'Coming soon'),
    selected: T('Vald', 'Selected'),
    back_settings: T('Tillbaka', 'Back'),
    ex: {
      title: T('Provläge – övningsprov', 'Practice test'),
      rules: [
        T('65 frågor – du behöver 52 rätt för att klara provet.', '65 questions – you need 52 correct to pass.'),
        T('50 minuter. Tiden går även om du lämnar sidan.', '50 minutes. The clock keeps running if you leave the page.'),
        T('Ingen rättning förrän du är klar. Du kan bläddra, flagga och ändra svar.', 'No marking until you finish. You can browse, flag and change answers.'),
        T('Obesvarade frågor räknas som fel.', 'Unanswered questions count as wrong.')
      ],
      notOfficial: T('Ett övningsprov som liknar Trafikverkets teoriprov – det är inte identiskt och inte en officiell källa.', 'A practice test similar to the Swedish Transport Administration theory test – not identical and not an official source.'),
      smallBank: T('Just nu finns det bara ett begränsat antal frågor, så du får ofta samma frågor i ny ordning.', 'There is currently a limited number of questions, so you will often see the same questions in a new order.'),
      start: T('Starta provet', 'Start the test'),
      resume: T('Fortsätt pågående prov', 'Resume test in progress'),
      resumeInfo: T('Du har ett prov som pågår.', 'You have a test in progress.'),
      startNew: T('Börja ett nytt prov', 'Start a new test'),
      history: T('Dina senaste prov', 'Your recent tests'),
      passedShort: T('Godkänd', 'Passed'), failedShort: T('Underkänd', 'Failed'),
      qOf: T('Fråga', 'Question'), of: T('av', 'of'),
      prev: T('Föregående', 'Previous'), next: T('Nästa', 'Next'),
      flag: T('Flagga', 'Flag'), unflag: T('Ta bort flagga', 'Remove flag'),
      overview: T('Översikt', 'Overview'), backToQuestion: T('Tillbaka till frågan', 'Back to question'),
      finish: T('Avsluta provet', 'Finish the test'),
      timeLeft: T('Tid kvar', 'Time left'),
      minutesLeft: T('minuter kvar', 'minutes left'),
      answered: T('besvarade', 'answered'), unansweredN: T('obesvarade', 'unanswered'), flaggedN: T('flaggade', 'flagged'),
      confirmTitle: T('Avsluta provet?', 'Finish the test?'),
      confirmBody: T('Du kan inte ändra något efter att du har avslutat.', 'You cannot change anything after finishing.'),
      confirmYes: T('Ja, avsluta och rätta', 'Yes, finish and mark'), confirmNo: T('Nej, fortsätt', 'No, keep going'),
      timeUp: T('Tiden är slut – provet har rättats.', 'Time is up – the test has been marked.'),
      resultPass: T('Godkänd!', 'Passed!'), resultFail: T('Inte godkänd den här gången', 'Not passed this time'),
      score: T('rätt av', 'correct out of'), passMark: T('Godkänt kräver', 'Pass mark'),
      timeUsed: T('Tid', 'Time'), byArea: T('Resultat per område', 'Result by area'),
      review: T('Granska dina fel', 'Review your mistakes'), allRight: T('Inga fel – snyggt!', 'No mistakes – well done!'),
      yourAnswer: T('Ditt svar', 'Your answer'), noAnswer: T('Obesvarad', 'Not answered'), correctAnswer: T('Rätt svar', 'Correct answer'),
      source: T('Källa', 'Source'), again: T('Nytt prov', 'New test'), toMenu: T('Till menyn', 'Back to menu'),
      disclaimerResult: T('Resultatet är en övning och ingen garanti för det riktiga provet.', 'This result is practice only and no guarantee for the real test.'),
      areas: {
        fordon: T('Fordon', 'Vehicle'), miljo: T('Miljö', 'Environment'), trafiksakerhet: T('Trafiksäkerhet', 'Traffic safety'),
        trafikregler: T('Trafikregler', 'Traffic rules'), personliga: T('Personligt', 'Personal')
      }
    }
  };

  const TOPICS = {
    hogerregel: T('Högerregeln', 'Right-hand rule'), vajning: T('Väjningsplikt & skyltar', 'Giving way & signs'),
    rondell: T('Cirkulationsplats', 'Roundabouts'), overgang: T('Övergångsställe & cykel', 'Crossings & cycling'),
    hastighet: T('Hastighet', 'Speed'), alkohol: T('Alkohol', 'Alcohol'), dack: T('Däck', 'Tyres'),
    parkering: T('Stanna & parkera', 'Stopping & parking'), mobil: T('Mobil i bilen', 'Phone in the car'),
    utryckning: T('Utryckningsfordon', 'Emergency vehicles'), signal: T('Signaler & polis', 'Signals & police'),
    vagmarken: T('Vägmärken', 'Road signs')
  };

  const RANKS = [
    { min: 100, t: T('Mästare på högerregeln 🏆', 'Master of the right-hand rule 🏆') },
    { min: 80, t: T('Trafikproffs', 'Traffic pro') },
    { min: 60, t: T('Körkortselev', 'Driving student') },
    { min: 40, t: T('Övningskörare', 'Learner driver') },
    { min: 0, t: T('Nybörjare – du lär dig!', 'Beginner – you are learning!') }
  ];

  const api = { SCENARIOS, QUESTIONS, SIGNS, UI, TOPICS, RANKS };
  if (typeof module !== 'undefined' && module.exports) module.exports = api; else root.DS = api;
})(typeof window !== 'undefined' ? window : globalThis);
