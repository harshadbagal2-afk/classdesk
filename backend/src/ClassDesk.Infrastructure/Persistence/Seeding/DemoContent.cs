using ClassDesk.Domain.Enums;

namespace ClassDesk.Infrastructure.Persistence.Seeding;

/// <summary>
/// Names, chapters, questions and short texts used by <see cref="DemoDataSeeder"/> to build realistic demo data.
/// </summary>
internal static class DemoContent
{
    // ───────────── People ─────────────

    public sealed record NamePool(string[] Boys, string[] Girls, string[] Surnames, string[] Fathers, string[] Mothers);

    public static readonly NamePool General = new(
        Boys:
        [
            "Aarav", "Advait", "Arjun", "Aryan", "Atharva", "Ayaan", "Chinmay", "Darshan", "Dhruv", "Eshan",
            "Gaurav", "Harsh", "Ishaan", "Jay", "Kartik", "Krish", "Laksh", "Manas", "Mihir", "Neel",
            "Nikhil", "Ojas", "Omkar", "Parth", "Pranav", "Rahul", "Reyansh", "Rishi", "Rohan", "Rudra",
            "Sahil", "Sai", "Samarth", "Sarthak", "Shaurya", "Shlok", "Siddharth", "Soham", "Tanmay", "Tejas",
            "Varun", "Ved", "Vihaan", "Viraj", "Vivaan", "Yash", "Yuvraj", "Aditya", "Anay", "Arnav",
            "Devansh", "Hrishikesh", "Kunal", "Mayank", "Nachiket", "Pratik", "Sanket", "Shreyas", "Swaraj", "Vedant",
            "Abhay", "Aniket", "Kabir", "Om", "Harshal", "Yashwant"
        ],
        Girls:
        [
            "Aadhya", "Aarohi", "Aditi", "Ananya", "Anika", "Anushka", "Avni", "Bhakti", "Diya", "Esha",
            "Gauri", "Isha", "Ishita", "Janhavi", "Kavya", "Khushi", "Kimaya", "Mahi", "Mansi", "Mira",
            "Mrunal", "Myra", "Neha", "Nidhi", "Ojasvi", "Pari", "Pooja", "Prachi", "Pranjal", "Radhika",
            "Riya", "Rutuja", "Saanvi", "Sakshi", "Samruddhi", "Sanika", "Sejal", "Shravani", "Shreya", "Shruti",
            "Siya", "Swara", "Tanvi", "Tanaya", "Urvi", "Vaishnavi", "Vedika", "Yashvi", "Ira", "Nandini",
            "Mitali", "Ketaki", "Sayali", "Purva", "Rucha", "Tejaswini", "Gargi", "Anvi", "Aarya", "Devika"
        ],
        Surnames:
        [
            "Deshmukh", "Patil", "Joshi", "Kulkarni", "Deshpande", "Pawar", "Shinde", "Jadhav", "More", "Gaikwad",
            "Chavan", "Bhosale", "Kale", "Sawant", "Kadam", "Mane", "Salunkhe", "Gokhale", "Apte", "Bapat",
            "Phadke", "Ranade", "Karve", "Sathe", "Thakur", "Naik", "Rane", "Wagh", "Kamble", "Nair",
            "Iyer", "Menon", "Reddy", "Rao", "Sharma", "Verma", "Gupta", "Agarwal", "Mehta", "Shah",
            "Desai", "Patel", "Mishra", "Tiwari", "Pandey", "Singh", "Chopra", "Malhotra", "Kapoor", "Bhatt",
            "Dixit", "Chitale", "Pathak", "Dalvi", "Lokhande", "Ghule"
        ],
        Fathers:
        [
            "Rajesh", "Sunil", "Anil", "Prashant", "Sachin", "Rahul", "Amol", "Nitin", "Sandeep", "Vivek",
            "Manoj", "Ajay", "Vijay", "Sanjay", "Mahesh", "Ganesh", "Santosh", "Deepak", "Yogesh", "Kiran",
            "Abhijit", "Nilesh", "Sameer", "Ashish", "Mukesh", "Vinod", "Pankaj", "Rakesh", "Suresh", "Girish",
            "Hemant", "Milind", "Umesh", "Mangesh", "Shrikant", "Sudhir", "Aniruddha", "Swapnil", "Prasad", "Shailesh"
        ],
        Mothers:
        [
            "Sunita", "Anita", "Kavita", "Smita", "Swati", "Priyanka", "Pooja", "Deepali", "Manisha", "Vaishali",
            "Sonali", "Rupali", "Madhavi", "Archana", "Seema", "Rekha", "Shilpa", "Jyoti", "Asha", "Meenal",
            "Varsha", "Ujwala", "Sarika", "Pallavi", "Shweta", "Aparna", "Rashmi", "Sheetal", "Aarti", "Prajakta",
            "Ashwini", "Snehal"
        ]);

    public static readonly NamePool Muslim = new(
        Boys: ["Faiz", "Imran", "Zaid", "Rehan", "Arham", "Zayan", "Ayaan"],
        Girls: ["Aisha", "Zara", "Inaya", "Alina", "Mehreen", "Sana"],
        Surnames: ["Khan", "Shaikh", "Sayyed", "Pathan", "Ansari", "Inamdar"],
        Fathers: ["Imtiaz", "Javed", "Salim", "Irfan", "Asif"],
        Mothers: ["Nazia", "Farah", "Shabana", "Rubina", "Ayesha"]);

    public static readonly NamePool Christian = new(
        Boys: ["Joel", "Aaron", "Ryan", "Ethan"],
        Girls: ["Sara", "Alisha", "Tanya", "Rhea"],
        Surnames: ["D'Souza", "Fernandes", "Pereira", "Rodrigues"],
        Fathers: ["Francis", "Joseph", "Anthony", "Peter"],
        Mothers: ["Maria", "Sandra", "Jessica", "Linda"]);

    public static readonly string[] Occupations =
    [
        "Software engineer", "Doctor", "Teacher", "Business owner", "Bank manager", "Chartered accountant",
        "Government officer", "Pharmacist", "Architect", "Civil engineer", "Lawyer", "Shop owner", "Nurse",
        "Sales manager", "Professor", "Mechanical engineer", "Homemaker", "Consultant", "Dentist", "Journalist"
    ];

    public static readonly (string Area, string Pin)[] PuneAreas =
    [
        ("Kothrud", "411038"), ("Aundh", "411007"), ("Baner", "411045"), ("Shivajinagar", "411005"),
        ("Deccan Gymkhana", "411004"), ("Karve Nagar", "411052"), ("Warje", "411058"), ("Erandwane", "411004"),
        ("Model Colony", "411016"), ("Sinhagad Road", "411041"), ("Bibwewadi", "411037"), ("Kondhwa", "411048"),
        ("Hadapsar", "411028"), ("Viman Nagar", "411014"), ("Kalyani Nagar", "411006"), ("Wakad", "411057"),
        ("Pashan", "411021"), ("Bavdhan", "411021"), ("Sadashiv Peth", "411030"), ("Prabhat Road", "411004")
    ];

    public static readonly (string Area, string Pin)[] MumbaiAreas =
    [
        ("Bandra West", "400050"), ("Khar West", "400052"), ("Santacruz West", "400054"), ("Andheri West", "400058"),
        ("Juhu", "400049"), ("Vile Parle East", "400057"), ("Mahim", "400016"), ("Dadar West", "400028"),
        ("Matunga", "400019"), ("Powai", "400076"), ("Goregaon West", "400062"), ("Malad West", "400064")
    ];

    public static readonly string[] Societies =
    [
        "Sai Residency", "Shanti Kunj", "Gokul Park", "Mayur Colony", "Sahyadri Heights", "Shivneri Apartments",
        "Laxmi Niwas", "Om Sai Society", "Ganga Park", "Kalpataru Towers", "Swapnapurti", "Vrindavan Society",
        "Sunshine Apartments", "Green Valley", "Silver Oak", "Anand Vihar"
    ];

    // ───────────── Chapters (teaching order) ─────────────

    public static readonly Dictionary<string, Dictionary<int, string[]>> Chapters = new()
    {
        ["MATH"] = new()
        {
            [6] = ["Knowing Our Numbers", "Whole Numbers", "Playing with Numbers", "Basic Geometrical Ideas", "Understanding Elementary Shapes", "Integers", "Fractions", "Decimals", "Data Handling", "Mensuration", "Algebra", "Ratio and Proportion"],
            [7] = ["Integers", "Fractions and Decimals", "Data Handling", "Simple Equations", "Lines and Angles", "The Triangle and its Properties", "Comparing Quantities", "Rational Numbers", "Perimeter and Area", "Algebraic Expressions", "Exponents and Powers", "Symmetry"],
            [8] = ["Rational Numbers", "Linear Equations in One Variable", "Understanding Quadrilaterals", "Data Handling", "Squares and Square Roots", "Cubes and Cube Roots", "Comparing Quantities", "Algebraic Expressions and Identities", "Mensuration", "Exponents and Powers", "Direct and Inverse Proportions", "Factorisation"],
            [9] = ["Number Systems", "Polynomials", "Coordinate Geometry", "Linear Equations in Two Variables", "Introduction to Euclid's Geometry", "Lines and Angles", "Triangles", "Quadrilaterals", "Circles", "Heron's Formula", "Surface Areas and Volumes", "Statistics"],
            [10] = ["Real Numbers", "Polynomials", "Pair of Linear Equations in Two Variables", "Quadratic Equations", "Arithmetic Progressions", "Triangles", "Coordinate Geometry", "Introduction to Trigonometry", "Some Applications of Trigonometry", "Circles", "Areas Related to Circles", "Surface Areas and Volumes", "Statistics", "Probability"],
        },
        ["SCI"] = new()
        {
            [6] = ["Food: Where Does It Come From?", "Components of Food", "Fibre to Fabric", "Sorting Materials into Groups", "Separation of Substances", "Changes Around Us", "Getting to Know Plants", "Body Movements", "The Living Organisms and Their Surroundings", "Motion and Measurement of Distances", "Light, Shadows and Reflections", "Electricity and Circuits", "Fun with Magnets"],
            [7] = ["Nutrition in Plants", "Nutrition in Animals", "Heat", "Acids, Bases and Salts", "Physical and Chemical Changes", "Respiration in Organisms", "Transportation in Animals and Plants", "Reproduction in Plants", "Motion and Time", "Electric Current and its Effects", "Light", "Forests: Our Lifeline"],
            [8] = ["Crop Production and Management", "Microorganisms: Friend and Foe", "Coal and Petroleum", "Combustion and Flame", "Conservation of Plants and Animals", "Reproduction in Animals", "Reaching the Age of Adolescence", "Force and Pressure", "Friction", "Sound", "Chemical Effects of Electric Current", "Some Natural Phenomena", "Light"],
            [9] = ["Matter in Our Surroundings", "Is Matter Around Us Pure?", "Atoms and Molecules", "Structure of the Atom", "The Fundamental Unit of Life", "Tissues", "Motion", "Force and Laws of Motion", "Gravitation", "Work and Energy", "Sound", "Improvement in Food Resources"],
            [10] = ["Chemical Reactions and Equations", "Acids, Bases and Salts", "Metals and Non-metals", "Carbon and its Compounds", "Life Processes", "Control and Coordination", "How do Organisms Reproduce?", "Heredity", "Light – Reflection and Refraction", "The Human Eye and the Colourful World", "Electricity", "Magnetic Effects of Electric Current", "Our Environment"],
        },
        ["ENG"] = new()
        {
            [6] = ["Who Did Patrick's Homework?", "How the Dog Found Himself a New Master!", "Taro's Reward", "An Indian-American Woman in Space: Kalpana Chawla", "A Different Kind of School", "Who I Am", "Fair Play", "A Game of Chance"],
            [7] = ["Three Questions", "A Gift of Chappals", "Gopal and the Hilsa Fish", "The Ashes That Made Trees Bloom", "Quality", "Expert Detectives", "The Invention of Vita-Wonk", "Fire: Friend and Foe"],
            [8] = ["The Best Christmas Present in the World", "The Tsunami", "Glimpses of the Past", "Bepin Choudhury's Lapse of Memory", "The Summit Within", "This is Jody's Fawn", "A Visit to Cambridge", "A Short Monsoon Diary"],
            [9] = ["The Fun They Had", "The Sound of Music", "The Little Girl", "A Truly Beautiful Mind", "The Snake and the Mirror", "My Childhood", "Reach for the Top", "Kathmandu", "If I Were You"],
            [10] = ["A Letter to God", "Nelson Mandela: Long Walk to Freedom", "Two Stories about Flying", "From the Diary of Anne Frank", "Glimpses of India", "Mijbil the Otter", "Madam Rides the Bus", "The Sermon at Benares", "The Proposal"],
        },
        ["HIST"] = new()
        {
            [6] = ["What, Where, How and When?", "From Hunting-Gathering to Growing Food", "In the Earliest Cities", "What Books and Burials Tell Us", "Kingdoms, Kings and an Early Republic", "New Questions and Ideas", "Ashoka, the Emperor Who Gave Up War", "Vital Villages, Thriving Towns"],
            [7] = ["Tracing Changes Through a Thousand Years", "New Kings and Kingdoms", "The Delhi Sultans", "The Mughal Empire", "Rulers and Buildings", "Towns, Traders and Craftspersons", "Tribes, Nomads and Settled Communities", "Eighteenth-Century Political Formations"],
            [8] = ["How, When and Where", "From Trade to Territory", "Ruling the Countryside", "Tribals, Dikus and the Vision of a Golden Age", "When People Rebel: 1857 and After", "Civilising the Native, Educating the Nation", "Women, Caste and Reform", "The Making of the National Movement: 1870s-1947"],
            [9] = ["The French Revolution", "Socialism in Europe and the Russian Revolution", "Nazism and the Rise of Hitler", "Forest Society and Colonialism", "Pastoralists in the Modern World"],
            [10] = ["The Rise of Nationalism in Europe", "Nationalism in India", "The Making of a Global World", "The Age of Industrialisation", "Print Culture and the Modern World"],
        },
        ["GEO"] = new()
        {
            [6] = ["The Earth in the Solar System", "Globe: Latitudes and Longitudes", "Motions of the Earth", "Maps", "Major Domains of the Earth", "Major Landforms of the Earth", "Our Country – India", "India: Climate, Vegetation and Wildlife"],
            [7] = ["Environment", "Inside Our Earth", "Our Changing Earth", "Air", "Water", "Natural Vegetation and Wildlife", "Human Environment – Settlement, Transport and Communication", "Life in the Deserts"],
            [8] = ["Resources", "Land, Soil, Water, Natural Vegetation and Wildlife Resources", "Mineral and Power Resources", "Agriculture", "Industries", "Human Resources"],
            [9] = ["India – Size and Location", "Physical Features of India", "Drainage", "Climate", "Natural Vegetation and Wildlife", "Population"],
            [10] = ["Resources and Development", "Forest and Wildlife Resources", "Water Resources", "Agriculture", "Minerals and Energy Resources", "Manufacturing Industries", "Lifelines of National Economy"],
        },
        ["COMP"] = new()
        {
            [6] = ["Parts of a Computer", "Input and Output Devices", "Drawing with Paint", "Typing Practice", "Internet Basics", "Introduction to Scratch"],
            [7] = ["Operating System Basics", "Word Processing", "Spreadsheet Basics", "Internet Safety", "Scratch: Games and Animations", "Making Presentations"],
            [8] = ["Computer Networks", "Spreadsheet Formulas and Charts", "HTML Basics", "Introduction to Python", "Cyber Safety", "Algorithms and Flowcharts"],
            [9] = ["Introduction to Python", "Variables and Data Types", "Conditional Statements", "Loops in Python", "Cyber Ethics", "Digital Documentation"],
            [10] = ["Lists and Dictionaries in Python", "Functions in Python", "Database Concepts", "SQL Basics", "HTML and CSS", "Cyber Security"],
        },
        // Coaching (grade 10 = foundation batch).
        ["PHY"] = new()
        {
            [10] = ["Light – Reflection and Refraction", "The Human Eye and the Colourful World", "Electricity", "Magnetic Effects of Electric Current"],
            [11] = ["Units and Measurements", "Kinematics", "Laws of Motion", "Work, Energy and Power", "Rotational Motion", "Gravitation", "Properties of Matter", "Thermodynamics", "Oscillations and Waves"],
            [12] = ["Electrostatics", "Current Electricity", "Magnetic Effects of Current", "Electromagnetic Induction", "Alternating Current", "Ray Optics", "Wave Optics", "Modern Physics", "Semiconductors"],
        },
        ["CHEM"] = new()
        {
            [10] = ["Chemical Reactions and Equations", "Acids, Bases and Salts", "Metals and Non-metals", "Carbon and its Compounds"],
            [11] = ["Mole Concept", "Atomic Structure", "Periodic Table", "Chemical Bonding", "Thermodynamics", "Equilibrium", "Redox Reactions", "Organic Chemistry: Basic Principles", "Hydrocarbons"],
            [12] = ["Solutions", "Electrochemistry", "Chemical Kinetics", "d- and f-Block Elements", "Coordination Compounds", "Haloalkanes and Haloarenes", "Alcohols, Phenols and Ethers", "Aldehydes and Ketones", "Biomolecules"],
        },
        ["BIO"] = new()
        {
            [10] = ["Life Processes", "Control and Coordination", "How do Organisms Reproduce?", "Heredity"],
            [11] = ["The Living World", "Cell: The Unit of Life", "Cell Cycle and Cell Division", "Biomolecules", "Plant Kingdom", "Animal Kingdom", "Photosynthesis in Higher Plants", "Breathing and Exchange of Gases", "Body Fluids and Circulation"],
            [12] = ["Sexual Reproduction in Flowering Plants", "Human Reproduction", "Principles of Inheritance and Variation", "Molecular Basis of Inheritance", "Evolution", "Human Health and Disease", "Biotechnology: Principles and Processes", "Organisms and Populations", "Ecosystem"],
        },
    };

    /// <summary>Coaching maths (grades 11–12; the foundation batch uses the school grade 10 list).</summary>
    public static readonly Dictionary<int, string[]> CoachingMath = new()
    {
        [11] = ["Sets", "Relations and Functions", "Trigonometric Functions", "Complex Numbers", "Permutations and Combinations", "Binomial Theorem", "Sequences and Series", "Straight Lines", "Limits and Derivatives"],
        [12] = ["Matrices", "Determinants", "Continuity and Differentiability", "Applications of Derivatives", "Integrals", "Differential Equations", "Vectors", "Three Dimensional Geometry", "Probability"],
    };

    public static readonly string[] HindiTopics = ["संधि", "समास", "मुहावरे और लोकोक्तियाँ", "पत्र लेखन", "निबंध लेखन", "अनुच्छेद लेखन", "पर्यायवाची और विलोम शब्द", "वाक्य के भेद", "कबीर की साखियाँ"];
    public static readonly string[] MarathiTopics = ["समास", "अलंकार", "वाक्प्रचार", "पत्रलेखन", "निबंधलेखन", "शब्दसिद्धी", "काळ", "प्रयोग", "कवितेचे रसग्रहण"];

    // ───────────── Homework ─────────────

    public static readonly (string Title, string Description)[] EnglishWriting =
    [
        ("Letter to the editor: traffic near our school", "Write a letter to the editor of a Pune newspaper about traffic jams near the school gate. Suggest two solutions. (120–150 words)"),
        ("Diary entry: a rainy day", "Write a diary entry about a heavy-rain day in Pune. Describe what you saw and how you felt. (100–120 words)"),
        ("Story writing: The lost key", "Complete the story that begins: 'When Meera reached home, she realised the key was missing…' (150 words)"),
        ("Notice: inter-house quiz competition", "As secretary of the quiz club, write a notice for the inter-house quiz competition. (50 words, in a box)"),
        ("Grammar worksheet: reported speech", "Change the 15 sentences in the worksheet from direct to reported speech."),
        ("Article: why reading still matters", "Write an article for the school magazine on why reading books still matters. (150–200 words)"),
        ("Unseen passage practice", "Read the unseen passage shared in class and answer all the questions in full sentences."),
        ("Book review", "Review a book you read this month: title, author, what you liked, and who you would recommend it to."),
    ];

    public static readonly (string Title, string Description)[] HindiHomework =
    [
        ("पत्र लेखन: अवकाश के लिए प्रार्थना पत्र", "प्रधानाचार्य को दो दिन के अवकाश के लिए प्रार्थना पत्र लिखिए।"),
        ("निबंध: मेरा प्रिय त्योहार", "'मेरा प्रिय त्योहार' विषय पर 150 शब्दों में निबंध लिखिए।"),
        ("मुहावरों का वाक्य में प्रयोग", "दिए गए दस मुहावरों के अर्थ लिखकर उनका वाक्य में प्रयोग कीजिए।"),
        ("संधि-विच्छेद अभ्यास", "पाठ्यपुस्तक के अभ्यास में दिए गए सभी शब्दों का संधि-विच्छेद कीजिए।"),
        ("कबीर की साखियाँ: भावार्थ", "पहली पाँच साखियों का भावार्थ अपनी कॉपी में लिखिए।"),
        ("अनुच्छेद: वर्षा ऋतु", "'वर्षा ऋतु' पर 100 शब्दों में अनुच्छेद लिखिए।"),
    ];

    public static readonly (string Title, string Description)[] MarathiHomework =
    [
        ("पत्रलेखन: मित्राला पत्र", "दिवाळीच्या सुट्टीत केलेल्या सहलीबद्दल मित्राला पत्र लिहा."),
        ("निबंध: माझी शाळा", "'माझी शाळा' या विषयावर 150 शब्दांत निबंध लिहा."),
        ("वाक्प्रचारांचे अर्थ", "दिलेल्या दहा वाक्प्रचारांचे अर्थ लिहून त्यांचा वाक्यात उपयोग करा."),
        ("समास ओळखा", "सरावातील सामासिक शब्दांचा विग्रह करून समास ओळखा."),
        ("कवितेचे रसग्रहण", "पाठातील कवितेचे रसग्रहण तुमच्या शब्दांत लिहा."),
        ("उतारा वाचून उत्तरे लिहा", "दिलेला उतारा वाचून खालील प्रश्नांची उत्तरे लिहा."),
    ];

    public static readonly string[] AnswerTexts =
    [
        "Done in my notebook. I have solved all the questions.",
        "Completed. Question 7 was tricky, so I have written two methods.",
        "Submitted the worksheet. All answers are in my notebook.",
        "Finished the work. Please check the last two answers.",
        "Done. I have also drawn the diagrams with labels.",
        "Completed all parts. I needed help with one question; I'll ask in class.",
        "Homework done and checked once.",
        "All questions answered in full sentences.",
    ];

    public static readonly string[] HindiAnswers = ["मैंने अपनी कॉपी में उत्तर लिख दिए हैं।", "गृहकार्य पूरा कर लिया है।"];
    public static readonly string[] MarathiAnswers = ["वहीत उत्तरे लिहिली आहेत.", "गृहपाठ पूर्ण केला आहे."];

    public static readonly string[] Feedback =
    [
        "Good work. Keep it up!", "Neat and correct.", "Well explained.", "Show all the steps next time.",
        "Check question 4 again.", "Excellent!", "Good effort. Revise the formulas once more.",
        "Diagrams need labels.", "Handwriting needs to be neater.", "Very good answers.", "Please submit on time.",
    ];

    // ───────────── Study material notes (PDF content) ─────────────

    public sealed record NoteSection(string Heading, string[] Points);

    public static readonly Dictionary<string, NoteSection[]> ChapterNotes = new()
    {
        ["Writing formats"] =
        [
            new("Formal letter", ["Sender's address and the date.", "Receiver's designation and address.", "Subject: one clear line.", "Salutation: Sir / Madam.", "Body: three short paragraphs — the purpose, the details, and your request.", "Closing: Yours faithfully, followed by your name."]),
            new("Notice", ["Name of the school and the word NOTICE.", "Date and a clear heading.", "What, when, where, and who can take part.", "Name and designation of the person writing it.", "Keep it within 50 words and put it in a box."]),
            new("Diary entry", ["Day, date and time at the top.", "Begin with 'Dear Diary'.", "Write in the first person and share your feelings.", "End with your name or initial."]),
            new("Article", ["A catchy title and 'By (your name)'.", "Introduction: why the topic matters.", "Two or three paragraphs with facts and examples.", "Conclusion with a suggestion or a call to action."]),
        ],
        ["Polynomials"] =
        [
            new("What this chapter covers", ["A polynomial in one variable x has terms like axⁿ, where n is a whole number.", "The degree is the highest power of the variable.", "Linear (degree 1), quadratic (degree 2) and cubic (degree 3) polynomials.", "A zero of p(x) is a value of x for which p(x) = 0."]),
            new("Key results", ["Remainder theorem: when p(x) is divided by (x − a), the remainder is p(a).", "Factor theorem: (x − a) is a factor of p(x) if p(a) = 0.", "(x + y)² = x² + 2xy + y²", "x² − y² = (x + y)(x − y)", "(x + y)³ = x³ + y³ + 3xy(x + y)"]),
            new("Practice", ["Find the remainder when x³ + 3x² + 3x + 1 is divided by (x + 1).", "Factorise 2x² + 7x + 3.", "Check whether (x − 2) is a factor of x³ − 4x² + x + 6."]),
        ],
        ["Coordinate Geometry"] =
        [
            new("Key ideas", ["The x-axis and the y-axis meet at the origin O(0, 0).", "A point is written as (x, y): x is the abscissa and y is the ordinate.", "The axes divide the plane into four quadrants: (+, +), (−, +), (−, −) and (+, −).", "A point on the x-axis has y = 0; a point on the y-axis has x = 0."]),
            new("Formulas (Class 10)", ["Distance between (x₁, y₁) and (x₂, y₂) = √[(x₂ − x₁)² + (y₂ − y₁)²].", "Midpoint = ((x₁ + x₂)/2, (y₁ + y₂)/2).", "Section formula for ratio m : n = ((mx₂ + nx₁)/(m + n), (my₂ + ny₁)/(m + n))."]),
            new("Practice", ["In which quadrant does (−3, 5) lie?", "Find the distance between (2, 3) and (4, 1).", "Find the point that divides the join of (−1, 7) and (4, −3) in the ratio 2 : 3."]),
        ],
        ["Linear Equations in Two Variables"] =
        [
            new("Key ideas", ["General form: ax + by + c = 0, where a and b are not both zero.", "Such an equation has infinitely many solutions.", "Every solution is a point on the straight line that is its graph.", "x = a is a line parallel to the y-axis; y = b is a line parallel to the x-axis."]),
            new("Practice", ["Write four solutions of 2x + y = 7.", "Draw the graph of x + y = 4.", "Check whether (2, 1) is a solution of 3x − 2y = 4."]),
        ],
        ["Triangles"] =
        [
            new("Key results", ["Congruence rules: SAS, ASA, AAS, SSS and RHS.", "Angles opposite equal sides of a triangle are equal.", "The angle opposite the longer side is larger.", "The sum of any two sides of a triangle is greater than the third side.", "Similar triangles have equal angles and proportional sides (Class 10)."]),
            new("Practice", ["Show that each angle of an equilateral triangle is 60°.", "In triangle ABC, AB = AC and angle B = 50°. Find angle A."]),
        ],
        ["Circles"] =
        [
            new("Key results", ["Equal chords subtend equal angles at the centre.", "The perpendicular from the centre to a chord bisects the chord.", "Equal chords are equidistant from the centre.", "The angle at the centre is double the angle at any point on the remaining part of the circle.", "Opposite angles of a cyclic quadrilateral add up to 180°.", "A tangent is perpendicular to the radius at the point of contact (Class 10)."]),
            new("Practice", ["A chord of length 8 cm is 3 cm from the centre. Find the radius.", "ABCD is a cyclic quadrilateral with angle A = 70°. Find angle C."]),
        ],
        ["Heron's Formula"] =
        [
            new("Key ideas", ["For a triangle with sides a, b and c, the semi-perimeter s = (a + b + c) / 2.", "Area = √[s(s − a)(s − b)(s − c)].", "Use it when the height of the triangle is not known.", "Split a quadrilateral into two triangles to find its area."]),
            new("Practice", ["Find the area of a triangle with sides 5 cm, 12 cm and 13 cm.", "Find the area of an equilateral triangle of side 10 cm using Heron's formula."]),
        ],
        ["Quadratic Equations"] =
        [
            new("Key ideas", ["Standard form: ax² + bx + c = 0, where a ≠ 0.", "Solve by splitting the middle term (factorisation).", "Quadratic formula: x = [−b ± √(b² − 4ac)] / 2a.", "Discriminant D = b² − 4ac: D > 0 two different real roots, D = 0 two equal roots, D < 0 no real roots."]),
            new("Practice", ["Solve x² − 7x + 12 = 0.", "Find the nature of the roots of 2x² − 3x + 5 = 0.", "The product of two consecutive positive integers is 306. Find the integers."]),
        ],
        ["Arithmetic Progressions"] =
        [
            new("Key ideas", ["In an AP each term is the previous term plus a fixed number d (the common difference).", "The nth term is a + (n − 1)d.", "Sum of the first n terms: S = n/2 [2a + (n − 1)d].", "Also S = n/2 (a + l), where l is the last term."]),
            new("Practice", ["Find the 20th term of 3, 8, 13, …", "How many two-digit numbers are divisible by 3?", "Find the sum of the first 15 multiples of 8."]),
        ],
        ["Introduction to Trigonometry"] =
        [
            new("Ratios", ["sin A = opposite / hypotenuse, cos A = adjacent / hypotenuse, tan A = opposite / adjacent.", "cosec A = 1/sin A, sec A = 1/cos A, cot A = 1/tan A.", "sin 30° = 1/2, cos 60° = 1/2, tan 45° = 1, sin 90° = 1."]),
            new("Identities", ["sin² A + cos² A = 1", "1 + tan² A = sec² A", "1 + cot² A = cosec² A"]),
            new("Practice", ["If sin A = 3/5, find cos A and tan A.", "Evaluate sin 60° cos 30° + sin 30° cos 60°."]),
        ],
        ["Motion"] =
        [
            new("Key ideas", ["Distance is the total path length; displacement is the shortest distance from start to finish, with direction.", "Speed = distance / time; velocity = displacement / time.", "Acceleration a = (v − u) / t.", "The slope of a distance–time graph gives speed; the area under a velocity–time graph gives displacement."]),
            new("Equations of motion", ["v = u + at", "s = ut + ½at²", "v² = u² + 2as"]),
            new("Practice", ["A bus speeds up from rest to 20 m/s in 10 s. Find its acceleration.", "A train moving at 25 m/s stops 50 s after the brakes are applied. Find the distance it covers."]),
        ],
        ["Force and Laws of Motion"] =
        [
            new("Newton's laws", ["First law: a body stays at rest or in uniform motion unless an unbalanced force acts on it (inertia).", "Second law: F = ma; force equals the rate of change of momentum.", "Third law: every action has an equal and opposite reaction.", "Momentum p = mv (unit kg m/s) is conserved when no outside force acts."]),
            new("Practice", ["Find the force needed to give a 5 kg mass an acceleration of 3 m/s².", "A 10 g bullet leaves a 2 kg gun at 400 m/s. Find the recoil velocity of the gun."]),
        ],
        ["Gravitation"] =
        [
            new("Key ideas", ["Universal law of gravitation: F = G m₁m₂ / r², where G = 6.67 × 10⁻¹¹ N m² kg⁻².", "Acceleration due to gravity on Earth, g ≈ 9.8 m/s².", "Weight W = mg. Mass stays the same everywhere; weight changes.", "On the Moon, weight is about one-sixth of the weight on Earth.", "Pressure = thrust / area; Archimedes' principle explains why things float."]),
            new("Practice", ["What is the weight of a 50 kg person on Earth?", "Why does a sharp knife cut better than a blunt one?"]),
        ],
        ["Atoms and Molecules"] =
        [
            new("Key ideas", ["Law of conservation of mass and law of constant proportions.", "An atom is the smallest particle of an element; a molecule is a group of bonded atoms.", "Molecular mass is the sum of atomic masses: H₂O = 2(1) + 16 = 18 u.", "One mole contains 6.022 × 10²³ particles (Avogadro's number)."]),
            new("Practice", ["Write the formulas of sodium chloride, calcium oxide and aluminium sulphate.", "Find the molecular mass of CO₂.", "How many moles are there in 36 g of water?"]),
        ],
        ["Tissues"] =
        [
            new("Key ideas", ["A tissue is a group of similar cells doing a particular job.", "Plant tissues: meristematic (growing) and permanent (parenchyma, collenchyma, sclerenchyma, xylem and phloem).", "Animal tissues: epithelial, connective, muscular and nervous.", "Blood and bone are connective tissues; muscles can be striated, smooth or cardiac."]),
            new("Practice", ["Where is meristematic tissue found in plants?", "Name the tissue that carries water in plants."]),
        ],
        ["Chemical Reactions and Equations"] =
        [
            new("Key ideas", ["Balance a chemical equation so that each element has the same number of atoms on both sides.", "Types of reactions: combination, decomposition, displacement, double displacement and redox.", "Oxidation is gain of oxygen or loss of hydrogen; reduction is the opposite.", "Corrosion (rusting of iron) and rancidity (spoiling of fats) are effects of oxidation."]),
            new("Practice", ["Balance: Fe + H₂O → Fe₃O₄ + H₂.", "Why are iron gates painted?", "Name the type of reaction: CaCO₃ → CaO + CO₂."]),
        ],
        ["Acids, Bases and Salts"] =
        [
            new("Key ideas", ["Acids turn blue litmus red; bases turn red litmus blue.", "Acid + base → salt + water (neutralisation).", "pH runs from 0 to 14: below 7 is acidic, 7 is neutral, above 7 is basic.", "Acids react with metals to give hydrogen gas.", "Useful salts: baking soda (NaHCO₃), washing soda (Na₂CO₃·10H₂O), bleaching powder (CaOCl₂) and plaster of Paris (CaSO₄·½H₂O)."]),
            new("Practice", ["Why does tooth decay start when the pH in the mouth falls below 5.5?", "What happens when baking soda is heated?"]),
        ],
        ["Light – Reflection and Refraction"] =
        [
            new("Reflection", ["The angle of incidence equals the angle of reflection.", "For spherical mirrors, focal length f = R / 2.", "Mirror formula: 1/v + 1/u = 1/f; magnification m = −v/u."]),
            new("Refraction", ["Light bends when it goes from one medium into another; refractive index n = c / v.", "Lens formula: 1/v − 1/u = 1/f.", "Power of a lens P = 1/f (f in metres); the unit is the dioptre."]),
            new("Practice", ["A concave mirror has a radius of curvature of 30 cm. Find its focal length.", "Find the power of a convex lens of focal length 50 cm."]),
        ],
        ["Electricity"] =
        [
            new("Key ideas", ["Current I = Q / t; the unit is the ampere.", "Ohm's law: V = IR.", "Resistance R = ρL / A depends on length, area and material.", "In series R = R₁ + R₂ + …; in parallel 1/R = 1/R₁ + 1/R₂ + …", "Power P = VI = I²R = V²/R; household energy is measured in kWh (units)."]),
            new("Practice", ["Find the current through a 20 Ω resistor connected to a 10 V battery.", "Two 6 Ω resistors are joined in parallel. Find the total resistance.", "A 1000 W iron runs for 2 hours. How many units of electricity does it use?"]),
        ],
        ["Life Processes"] =
        [
            new("Key ideas", ["Nutrition can be autotrophic (photosynthesis) or heterotrophic.", "Photosynthesis: 6CO₂ + 6H₂O → C₆H₁₂O₆ + 6O₂, using sunlight and chlorophyll.", "Respiration releases energy from glucose; aerobic respiration needs oxygen.", "The heart pumps blood through arteries, veins and capillaries; plants use xylem and phloem.", "The nephron is the working unit of the kidney."]),
            new("Practice", ["Why is the human heart four-chambered?", "What does saliva do in digestion?"]),
        ],
        ["Kinematics"] =
        [
            new("Key ideas", ["Displacement, velocity and acceleration are vectors; distance and speed are scalars.", "For constant acceleration: v = u + at, s = ut + ½at², v² = u² + 2as.", "Distance covered in the nth second: u + a(2n − 1)/2.", "Relative velocity of A with respect to B: v_AB = v_A − v_B."]),
            new("Projectile motion", ["Range R = u² sin 2θ / g (largest at 45°).", "Maximum height H = u² sin² θ / 2g.", "Time of flight T = 2u sin θ / g."]),
            new("Practice", ["A ball is thrown up at 20 m/s. Find the maximum height (g = 10 m/s²).", "Find the range of a projectile thrown at 30 m/s at 45° (g = 10 m/s²)."]),
        ],
        ["Electrostatics"] =
        [
            new("Key ideas", ["Coulomb's law: F = kq₁q₂ / r², with k = 9 × 10⁹ N m² C⁻².", "Electric field E = F / q; for a point charge E = kq / r².", "Gauss's law: total flux = q(enclosed) / ε₀.", "Potential V = kq / r; work done W = qΔV."]),
            new("Capacitors", ["C = Q / V; for a parallel-plate capacitor C = ε₀A / d.", "Energy stored U = ½CV².", "Series: 1/C = 1/C₁ + 1/C₂; parallel: C = C₁ + C₂."]),
            new("Practice", ["Two charges of 2 μC each are 30 cm apart. Find the force between them.", "Find the energy stored in a 10 μF capacitor charged to 100 V."]),
        ],
        ["Mole Concept"] =
        [
            new("Key ideas", ["1 mole = 6.022 × 10²³ particles.", "Moles = given mass / molar mass.", "At STP, 1 mole of an ideal gas occupies 22.4 L.", "Molarity M = moles of solute / volume of solution in litres.", "The limiting reagent is used up first and decides how much product forms."]),
            new("Practice", ["How many molecules are there in 4.4 g of CO₂?", "Find the molarity of 4 g of NaOH dissolved to make 500 mL of solution."]),
        ],
        ["Chemical Bonding"] =
        [
            new("Key ideas", ["Ionic, covalent and coordinate bonds.", "VSEPR shapes: BeCl₂ linear, BF₃ trigonal planar, CH₄ tetrahedral, NH₃ pyramidal, H₂O bent.", "Hybridisation: sp (180°), sp² (120°), sp³ (109.5°).", "Bond order = (bonding electrons − antibonding electrons) / 2; O₂ has bond order 2.", "Hydrogen bonding explains the high boiling point of water."]),
            new("Practice", ["Predict the shape of PCl₅ and SF₆.", "Why is O₂ paramagnetic?"]),
        ],
        ["Cell: The Unit of Life"] =
        [
            new("Key ideas", ["Cell theory: all living things are made of cells, and new cells come from existing cells.", "Prokaryotic cells have no nuclear membrane; eukaryotic cells do.", "Mitochondria make ATP; chloroplasts carry out photosynthesis.", "Ribosomes make proteins: 70S in prokaryotes, 80S in eukaryotes.", "Lysosomes hold digestive enzymes; the Golgi body packs and sends out materials."]),
            new("Practice", ["Why are mitochondria called the powerhouse of the cell?", "List three differences between plant and animal cells."]),
        ],
        ["Breathing and Exchange of Gases"] =
        [
            new("Key ideas", ["Tidal volume is about 500 mL of air per breath.", "Oxygen is carried mainly as oxyhaemoglobin in red blood cells.", "About 70% of carbon dioxide is carried as bicarbonate.", "The breathing rhythm is controlled by a centre in the medulla of the brain."]),
            new("Practice", ["Define vital capacity.", "Why does the oxygen–haemoglobin curve have a sigmoid shape?"]),
        ],
        ["Limits and Derivatives"] =
        [
            new("Standard limits", ["lim (x→0) sin x / x = 1", "lim (x→a) (xⁿ − aⁿ)/(x − a) = naⁿ⁻¹", "lim (x→0) (eˣ − 1)/x = 1"]),
            new("Derivatives", ["d/dx (xⁿ) = nxⁿ⁻¹", "d/dx (sin x) = cos x; d/dx (cos x) = −sin x", "Product rule: (uv)′ = u′v + uv′", "Quotient rule: (u/v)′ = (u′v − uv′) / v²"]),
            new("Practice", ["Find lim (x→2) (x² − 4)/(x − 2).", "Differentiate x² sin x."]),
        ],
        ["Principles of Inheritance and Variation"] =
        [
            new("Key ideas", ["Mendel's laws: dominance, segregation and independent assortment.", "Monohybrid F₂ ratio: 3 : 1 (phenotype) and 1 : 2 : 1 (genotype).", "Dihybrid F₂ ratio: 9 : 3 : 3 : 1.", "Incomplete dominance (snapdragon flower colour) and codominance (ABO blood groups).", "Sex determination in humans: XX is female and XY is male."]),
            new("Practice", ["Explain a test cross with an example.", "Why is the ABO blood group an example of multiple alleles?"]),
        ],
    };

    public static NoteSection[] GenericNotes(string chapter) =>
    [
        new("What you will learn", [$"The main ideas of '{chapter}'.", "Important terms and what they mean.", "Solved examples from the textbook.", "Common mistakes and how to avoid them."]),
        new("How to revise", ["Read the chapter once and underline the key terms.", "Make a one-page summary in your own words.", "Solve the textbook exercises without looking at the answers.", "Note down your doubts and ask them in class."]),
        new("Practice", ["Answer the in-text questions.", "Solve the exercises at the end of the chapter.", "Try two questions from last year's question paper."]),
    ];

    // ───────────── Online exam questions ─────────────

    public sealed record Q(string Subject, int Grade, QuestionType Type, string Prompt, string[] Options, int[] Correct, string Difficulty = "Medium");

    public static readonly Q[] SchoolQuestions =
    [
        // Maths (grade 9)
        new("MATH", 9, QuestionType.SingleChoice, "Which of these is a rational number?", ["√2", "π", "0.75", "√3"], [2], "Easy"),
        new("MATH", 9, QuestionType.SingleChoice, "The degree of the polynomial 4x³ + 2x² − 7 is:", ["1", "2", "3", "4"], [2], "Easy"),
        new("MATH", 9, QuestionType.SingleChoice, "A point lies on the x-axis. Its y-coordinate is:", ["0", "1", "−1", "Equal to its x-coordinate"], [0], "Easy"),
        new("MATH", 9, QuestionType.SingleChoice, "How many solutions does the equation 2x + 3y = 6 have?", ["Exactly one", "Exactly two", "Infinitely many", "None"], [2]),
        new("MATH", 9, QuestionType.SingleChoice, "The area of a triangle with sides 3 cm, 4 cm and 5 cm is:", ["6 cm²", "12 cm²", "7.5 cm²", "10 cm²"], [0]),
        new("MATH", 9, QuestionType.SingleChoice, "Which of these is a factor of x² − 5x + 6?", ["(x + 2)", "(x − 2)", "(x + 3)", "(x − 6)"], [1]),
        new("MATH", 9, QuestionType.SingleChoice, "√64 + ∛27 equals:", ["9", "11", "13", "17"], [1], "Easy"),
        new("MATH", 9, QuestionType.TrueFalse, "Every natural number is a whole number.", ["True", "False"], [0], "Easy"),
        new("MATH", 9, QuestionType.MultipleChoice, "Which of these are prime numbers? (Choose all that apply.)", ["2", "9", "11", "15"], [0, 2]),
        new("MATH", 9, QuestionType.SingleChoice, "Opposite angles of a cyclic quadrilateral add up to:", ["90°", "180°", "270°", "360°"], [1]),
        new("MATH", 9, QuestionType.SingleChoice, "The perpendicular from the centre of a circle to a chord:", ["bisects the chord", "is equal to the radius", "is parallel to the chord", "doubles the chord"], [0]),
        new("MATH", 9, QuestionType.SingleChoice, "The mean of 2, 4, 6, 8 and 10 is:", ["5", "6", "7", "8"], [1], "Easy"),
        // Maths (grade 10)
        new("MATH", 10, QuestionType.SingleChoice, "The roots of x² − 5x + 6 = 0 are:", ["2 and 3", "−2 and −3", "1 and 6", "−1 and −6"], [0]),
        new("MATH", 10, QuestionType.SingleChoice, "The nth term of the AP 3, 7, 11, … is:", ["4n − 1", "3n + 4", "4n + 3", "n + 4"], [0]),
        new("MATH", 10, QuestionType.SingleChoice, "sin² θ + cos² θ equals:", ["0", "1", "2", "tan θ"], [1], "Easy"),
        new("MATH", 10, QuestionType.SingleChoice, "The discriminant of 2x² − 4x + 2 = 0 is:", ["0", "4", "8", "−8"], [0]),
        new("MATH", 10, QuestionType.SingleChoice, "The distance of the point (3, 4) from the origin is:", ["3", "4", "5", "7"], [2], "Easy"),
        new("MATH", 10, QuestionType.SingleChoice, "The midpoint of (2, 4) and (6, 8) is:", ["(4, 6)", "(3, 5)", "(8, 12)", "(2, 2)"], [0]),
        new("MATH", 10, QuestionType.SingleChoice, "tan 45° is equal to:", ["0", "1", "√3", "1/√3"], [1], "Easy"),
        new("MATH", 10, QuestionType.SingleChoice, "The probability of an impossible event is:", ["0", "1", "0.5", "−1"], [0], "Easy"),
        new("MATH", 10, QuestionType.TrueFalse, "Every quadratic equation has two real roots.", ["True", "False"], [1]),
        new("MATH", 10, QuestionType.SingleChoice, "The point dividing the join of (−1, 7) and (4, −3) in the ratio 2 : 3 is:", ["(1, 3)", "(2, 1)", "(1.5, 2)", "(3, 1)"], [0], "Hard"),
        // Maths (grades 6–8)
        new("MATH", 6, QuestionType.SingleChoice, "Which fraction is equal to 0.25?", ["1/2", "1/4", "2/5", "1/5"], [1], "Easy"),
        new("MATH", 6, QuestionType.SingleChoice, "3/4 + 1/8 = ?", ["4/12", "7/8", "1", "5/8"], [1]),
        new("MATH", 6, QuestionType.SingleChoice, "Which is the smallest: 0.5, 0.05, 0.55 or 0.505?", ["0.5", "0.05", "0.55", "0.505"], [1]),
        new("MATH", 6, QuestionType.SingleChoice, "The product of −3 and −4 is:", ["−12", "12", "−7", "7"], [1]),
        new("MATH", 6, QuestionType.SingleChoice, "Solve: x + 7 = 15", ["x = 8", "x = 22", "x = 7", "x = −8"], [0], "Easy"),
        new("MATH", 6, QuestionType.TrueFalse, "0.3 is greater than 0.25.", ["True", "False"], [0], "Easy"),
        new("MATH", 8, QuestionType.SingleChoice, "The area of a trapezium with parallel sides 6 cm and 10 cm and height 4 cm is:", ["32 cm²", "64 cm²", "40 cm²", "24 cm²"], [0]),
        new("MATH", 8, QuestionType.SingleChoice, "The volume of a cube of side 3 cm is:", ["9 cm³", "18 cm³", "27 cm³", "81 cm³"], [2], "Easy"),
        new("MATH", 8, QuestionType.SingleChoice, "The total surface area of a cuboid 4 cm × 3 cm × 2 cm is:", ["24 cm²", "52 cm²", "26 cm²", "48 cm²"], [1]),
        new("MATH", 8, QuestionType.SingleChoice, "The curved surface area of a cylinder is:", ["2πrh", "πr²h", "2πr(r + h)", "πrl"], [0]),
        // Science (grade 9)
        new("SCI", 9, QuestionType.SingleChoice, "The SI unit of force is:", ["Joule", "Newton", "Watt", "Pascal"], [1], "Easy"),
        new("SCI", 9, QuestionType.SingleChoice, "Which part of the cell is called its powerhouse?", ["Nucleus", "Mitochondria", "Ribosome", "Golgi body"], [1], "Easy"),
        new("SCI", 9, QuestionType.SingleChoice, "Acceleration due to gravity on Earth is about:", ["9.8 m/s²", "98 m/s²", "1.6 m/s²", "6.7 m/s²"], [0], "Easy"),
        new("SCI", 9, QuestionType.TrueFalse, "Sound can travel through a vacuum.", ["True", "False"], [1]),
        new("SCI", 9, QuestionType.SingleChoice, "The molecular mass of water (H₂O) is:", ["16 u", "17 u", "18 u", "20 u"], [2]),
        new("SCI", 9, QuestionType.SingleChoice, "A body at rest stays at rest unless a force acts on it. This is Newton's:", ["First law", "Second law", "Third law", "Law of gravitation"], [0]),
        // Science (grade 10)
        new("SCI", 10, QuestionType.SingleChoice, "Which of these is a chemical change?", ["Melting of ice", "Rusting of iron", "Dissolving sugar", "Breaking glass"], [1], "Easy"),
        new("SCI", 10, QuestionType.SingleChoice, "Which gas is given off when zinc reacts with dilute hydrochloric acid?", ["Oxygen", "Hydrogen", "Chlorine", "Carbon dioxide"], [1]),
        new("SCI", 10, QuestionType.SingleChoice, "The pH of a neutral solution is:", ["0", "7", "14", "1"], [1], "Easy"),
        new("SCI", 10, QuestionType.SingleChoice, "Which of these equations is balanced?", ["2H₂ + O₂ → 2H₂O", "H₂ + O₂ → H₂O", "2H + O₂ → H₂O", "H₂ + 2O₂ → H₂O"], [0]),
        new("SCI", 10, QuestionType.SingleChoice, "Respiration without oxygen is called:", ["Aerobic respiration", "Anaerobic respiration", "Photosynthesis", "Transpiration"], [1]),
        new("SCI", 10, QuestionType.MultipleChoice, "Which of these are metals? (Choose all that apply.)", ["Copper", "Sulphur", "Iron", "Carbon"], [0, 2]),
        new("SCI", 10, QuestionType.SingleChoice, "The image formed by a plane mirror is:", ["Real and inverted", "Virtual and erect", "Real and erect", "Virtual and inverted"], [1], "Easy"),
        new("SCI", 10, QuestionType.SingleChoice, "A concave mirror has a radius of curvature of 20 cm. Its focal length is:", ["10 cm", "20 cm", "40 cm", "5 cm"], [0]),
        new("SCI", 10, QuestionType.SingleChoice, "The power of a convex lens of focal length 50 cm is:", ["+0.5 D", "+2 D", "−2 D", "+50 D"], [1], "Hard"),
        new("SCI", 10, QuestionType.SingleChoice, "Ohm's law is written as:", ["V = IR", "P = VI", "F = ma", "E = mc²"], [0], "Easy"),
        new("SCI", 10, QuestionType.SingleChoice, "The unit of electrical resistance is:", ["Volt", "Ampere", "Ohm", "Coulomb"], [2], "Easy"),
        new("SCI", 10, QuestionType.SingleChoice, "Two 6 Ω resistors joined in parallel give a total resistance of:", ["12 Ω", "6 Ω", "3 Ω", "1 Ω"], [2]),
        new("SCI", 10, QuestionType.SingleChoice, "The heating effect of electric current is used in:", ["An electric iron", "An electric fan", "A magnetic compass", "A doorbell"], [0], "Easy"),
        new("SCI", 10, QuestionType.SingleChoice, "1 kilowatt-hour (kWh) is equal to:", ["3.6 × 10⁶ J", "3.6 × 10³ J", "1000 J", "60 J"], [0]),
        new("SCI", 10, QuestionType.SingleChoice, "If the length of a wire is doubled, its resistance:", ["Doubles", "Halves", "Stays the same", "Becomes four times"], [0]),
        new("SCI", 10, QuestionType.SingleChoice, "A bulb rated 220 V, 100 W draws a current of about:", ["0.45 A", "2.2 A", "4.5 A", "0.22 A"], [0], "Hard"),
        new("SCI", 10, QuestionType.TrueFalse, "In a series circuit, the same current flows through every resistor.", ["True", "False"], [0]),
        new("SCI", 10, QuestionType.ShortAnswer, "State the two laws of reflection of light.", [], [], "Medium"),
        new("SCI", 10, QuestionType.ShortAnswer, "Why does a pencil look bent when it is partly dipped in water?", [], [], "Medium"),
        // Science (grade 8)
        new("SCI", 8, QuestionType.SingleChoice, "Malaria is caused by:", ["A bacterium", "A virus", "A protozoan (Plasmodium)", "A fungus"], [2]),
        new("SCI", 8, QuestionType.SingleChoice, "Milk turns into curd because of:", ["Yeast", "Lactobacillus bacteria", "A virus", "Algae"], [1], "Easy"),
        new("SCI", 8, QuestionType.SingleChoice, "Which of these is a fossil fuel?", ["Wood", "Coal", "Biogas", "Ethanol"], [1], "Easy"),
        new("SCI", 8, QuestionType.SingleChoice, "Vaccines protect us by:", ["Killing all germs in the air", "Building immunity against a disease", "Lowering body temperature", "Replacing blood cells"], [1]),
        new("SCI", 8, QuestionType.TrueFalse, "Yeast is used to make bread rise.", ["True", "False"], [0], "Easy"),
        new("SCI", 8, QuestionType.SingleChoice, "The process of converting sugar into alcohol by yeast is called:", ["Fermentation", "Pasteurisation", "Sterilisation", "Nitrogen fixation"], [0]),
        // English
        new("ENG", 0, QuestionType.SingleChoice, "Choose the correct form: She ___ to school every day.", ["go", "goes", "going", "gone"], [1], "Easy"),
        new("ENG", 0, QuestionType.SingleChoice, "Which sentence is in the passive voice?", ["The letter was written by Riya.", "Riya wrote the letter.", "Riya is writing the letter.", "Riya writes letters."], [0]),
        new("ENG", 0, QuestionType.SingleChoice, "Choose the correct article: He is ___ honest man.", ["a", "an", "the", "no article"], [1], "Easy"),
        new("ENG", 0, QuestionType.SingleChoice, "He said, \"I am tired.\" In reported speech this is:", ["He said that he was tired.", "He said that I am tired.", "He says he was tired.", "He said that he is being tired."], [0]),
        new("ENG", 0, QuestionType.SingleChoice, "Which word means the same as 'brave'?", ["Timid", "Courageous", "Lazy", "Weak"], [1], "Easy"),
        new("ENG", 0, QuestionType.SingleChoice, "Choose the correct modal: You ___ wear a helmet while riding.", ["must", "might", "would", "may"], [0]),
        new("ENG", 0, QuestionType.SingleChoice, "Who wrote 'The Fun They Had'?", ["Isaac Asimov", "R. K. Narayan", "Ruskin Bond", "Rabindranath Tagore"], [0]),
        new("ENG", 0, QuestionType.SingleChoice, "Fill in the blank: Neither the teacher nor the students ___ present.", ["was", "were", "is", "has"], [1], "Hard"),
        new("ENG", 0, QuestionType.TrueFalse, "'Their' and 'there' mean the same thing.", ["True", "False"], [1], "Easy"),
        new("ENG", 0, QuestionType.SingleChoice, "Choose the correct tense: By next June, we ___ here for five years.", ["will live", "will have lived", "lived", "are living"], [1], "Hard"),
    ];

    public static readonly Q[] CoachingQuestions =
    [
        new("PHY", 11, QuestionType.SingleChoice, "A body starts from rest with acceleration 2 m/s². Its velocity after 5 s is:", ["5 m/s", "10 m/s", "20 m/s", "2.5 m/s"], [1], "Easy"),
        new("PHY", 11, QuestionType.SingleChoice, "The dimensional formula of force is:", ["[MLT⁻²]", "[ML²T⁻²]", "[MLT⁻¹]", "[ML⁻¹T⁻²]"], [0]),
        new("PHY", 11, QuestionType.SingleChoice, "A projectile has its maximum range when thrown at:", ["30°", "45°", "60°", "90°"], [1], "Easy"),
        new("PHY", 11, QuestionType.SingleChoice, "The work done by a force perpendicular to the displacement is:", ["Maximum", "Zero", "Negative", "Infinite"], [1]),
        new("PHY", 11, QuestionType.SingleChoice, "A ball thrown up at 20 m/s rises to a height of (g = 10 m/s²):", ["10 m", "20 m", "40 m", "80 m"], [1]),
        new("PHY", 11, QuestionType.SingleChoice, "Escape velocity from the Earth's surface is about:", ["7.9 km/s", "11.2 km/s", "3 km/s", "15 km/s"], [1], "Easy"),
        new("PHY", 11, QuestionType.SingleChoice, "The range of a projectile thrown at 30 m/s at 45° is (g = 10 m/s²):", ["45 m", "90 m", "60 m", "30 m"], [1], "Hard"),
        new("PHY", 12, QuestionType.SingleChoice, "The SI unit of electric potential is:", ["Volt", "Ampere", "Ohm", "Farad"], [0], "Easy"),
        new("PHY", 12, QuestionType.SingleChoice, "Two charges of 2 μC each are 30 cm apart. The force between them is:", ["0.4 N", "4 N", "0.04 N", "40 N"], [0], "Hard"),
        new("PHY", 12, QuestionType.SingleChoice, "The capacitance of a parallel-plate capacitor is:", ["ε₀A / d", "ε₀d / A", "A / ε₀d", "ε₀Ad"], [0]),
        new("PHY", 12, QuestionType.SingleChoice, "Energy stored in a capacitor is:", ["½CV²", "CV²", "½QV²", "Q²C"], [0]),
        new("PHY", 12, QuestionType.SingleChoice, "Lenz's law is a consequence of the conservation of:", ["Charge", "Energy", "Momentum", "Mass"], [1]),
        new("CHEM", 11, QuestionType.SingleChoice, "The number of moles in 18 g of water is:", ["0.5", "1", "2", "18"], [1], "Easy"),
        new("CHEM", 11, QuestionType.SingleChoice, "Avogadro's number is about:", ["6.022 × 10²³", "6.022 × 10²²", "3.0 × 10⁸", "1.6 × 10⁻¹⁹"], [0], "Easy"),
        new("CHEM", 11, QuestionType.SingleChoice, "The hybridisation of carbon in methane is:", ["sp", "sp²", "sp³", "dsp²"], [2]),
        new("CHEM", 11, QuestionType.SingleChoice, "Which quantum number gives the shape of an orbital?", ["Principal", "Azimuthal", "Magnetic", "Spin"], [1]),
        new("CHEM", 11, QuestionType.SingleChoice, "Which element has the highest electronegativity?", ["Oxygen", "Fluorine", "Chlorine", "Nitrogen"], [1], "Easy"),
        new("CHEM", 11, QuestionType.SingleChoice, "The pH of 0.001 M HCl is:", ["1", "2", "3", "11"], [2]),
        new("CHEM", 11, QuestionType.SingleChoice, "The shape of an NH₃ molecule is:", ["Trigonal planar", "Pyramidal", "Tetrahedral", "Linear"], [1]),
        new("CHEM", 12, QuestionType.SingleChoice, "The IUPAC name of CH₃CH₂OH is:", ["Methanol", "Ethanol", "Propanol", "Ethanal"], [1], "Easy"),
        new("CHEM", 12, QuestionType.SingleChoice, "For a first-order reaction, the half-life is:", ["Independent of the initial concentration", "Directly proportional to the initial concentration", "Inversely proportional to the initial concentration", "Equal to the rate constant"], [0], "Hard"),
        new("CHEM", 12, QuestionType.SingleChoice, "Which of these is a colligative property?", ["Osmotic pressure", "Density", "Viscosity", "Colour"], [0]),
        new("CHEM", 12, QuestionType.SingleChoice, "Glucose is an example of:", ["A monosaccharide", "A disaccharide", "A polysaccharide", "A protein"], [0], "Easy"),
        new("MATH", 11, QuestionType.SingleChoice, "The number of subsets of a set with 3 elements is:", ["3", "6", "8", "9"], [2], "Easy"),
        new("MATH", 11, QuestionType.SingleChoice, "lim (x→0) sin x / x equals:", ["0", "1", "∞", "Does not exist"], [1], "Easy"),
        new("MATH", 11, QuestionType.SingleChoice, "The derivative of x³ is:", ["3x²", "x²", "3x", "x⁴/4"], [0], "Easy"),
        new("MATH", 11, QuestionType.SingleChoice, "The slope of the line 2x − y + 3 = 0 is:", ["2", "−2", "1/2", "3"], [0]),
        new("MATH", 11, QuestionType.SingleChoice, "If sin θ = 3/5 and θ is acute, cos θ is:", ["4/5", "3/4", "5/3", "5/4"], [0]),
        new("MATH", 11, QuestionType.SingleChoice, "lim (x→2) (x² − 4)/(x − 2) equals:", ["0", "2", "4", "Does not exist"], [2]),
        new("MATH", 12, QuestionType.SingleChoice, "∫ 2x dx equals:", ["x² + C", "2x² + C", "x + C", "2 + C"], [0], "Easy"),
        new("MATH", 12, QuestionType.SingleChoice, "If A is a 2 × 3 matrix and B is a 3 × 2 matrix, AB is:", ["2 × 2", "3 × 3", "2 × 3", "Not defined"], [0]),
        new("MATH", 12, QuestionType.SingleChoice, "The derivative of sin x is:", ["cos x", "−cos x", "sin x", "−sin x"], [0], "Easy"),
        new("MATH", 12, QuestionType.SingleChoice, "The determinant of [[2, 1], [3, 4]] is:", ["5", "11", "8", "−5"], [0]),
        new("BIO", 11, QuestionType.SingleChoice, "Which organelle is called the 'suicide bag' of the cell?", ["Lysosome", "Ribosome", "Mitochondrion", "Golgi body"], [0], "Easy"),
        new("BIO", 11, QuestionType.SingleChoice, "Ribosomes in eukaryotic cells are of the type:", ["70S", "80S", "60S", "90S"], [1]),
        new("BIO", 11, QuestionType.SingleChoice, "The site of photosynthesis in a plant cell is the:", ["Mitochondrion", "Chloroplast", "Nucleus", "Vacuole"], [1], "Easy"),
        new("BIO", 11, QuestionType.SingleChoice, "About how much CO₂ is carried in blood as bicarbonate?", ["20%", "50%", "70%", "97%"], [2]),
        new("BIO", 11, QuestionType.SingleChoice, "The breathing rhythm centre is located in the:", ["Cerebrum", "Medulla", "Cerebellum", "Spinal cord"], [1]),
        new("BIO", 12, QuestionType.SingleChoice, "DNA replication is:", ["Conservative", "Semi-conservative", "Dispersive", "Non-conservative"], [1]),
        new("BIO", 12, QuestionType.SingleChoice, "The dihybrid F₂ phenotypic ratio is:", ["3 : 1", "1 : 2 : 1", "9 : 3 : 3 : 1", "1 : 1"], [2], "Easy"),
        new("BIO", 12, QuestionType.SingleChoice, "ABO blood groups in humans show:", ["Incomplete dominance", "Codominance", "Polygenic inheritance", "Linkage"], [1]),
        new("BIO", 12, QuestionType.SingleChoice, "The number of chromosomes in a human body cell is:", ["23", "44", "46", "48"], [2], "Easy"),
        new("BIO", 12, QuestionType.SingleChoice, "Mendel did his experiments on:", ["The garden pea", "The fruit fly", "Maize", "Bacteria"], [0], "Easy"),
    ];
}
