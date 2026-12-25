/// Skill names by domain (`engine/nlp/skills-taxonomy.ts`), generated from the source. Redaction uses them to tell a
/// skill from a name.
module Ats.Taxonomy

let skills : (string * string list) list =
    [
      "programming languages",
      [
        "javascript"; "typescript"; "python"; "java"; "c++"; "c#"; "go"; "rust"; "ruby"; "php"; "swift"; "kotlin"
        "scala"; "r"; "matlab"; "perl"; "haskell"; "elixir"; "dart"; "lua"; "objective-c"; "assembly"; "sql"; "html"
        "css"
      ]
      "frontend development",
      [
        "react"; "angular"; "vue"; "svelte"; "next.js"; "nuxt"; "tailwind css"; "sass"; "css modules"; "webpack"
        "vite"; "storybook"; "jest"; "cypress"; "playwright"; "responsive design"; "web accessibility"; "wcag"
        "single page application"; "progressive web app"; "pwa"
      ]
      "backend development",
      [
        "node.js"; "express"; "django"; "flask"; "fastapi"; "spring boot"; "ruby on rails"; ".net"; "laravel"
        "rest api"; "graphql"; "grpc"; "websockets"; "microservices"; "serverless"; "api gateway"; "message queue"
        "rabbitmq"; "kafka"; "redis"
      ]
      "databases",
      [
        "postgresql"; "mysql"; "mongodb"; "redis"; "elasticsearch"; "dynamodb"; "cassandra"; "sqlite"; "oracle"
        "sql server"; "neo4j"; "firebase"; "supabase"; "prisma"; "sequelize"; "database design"; "data modeling"
        "query optimization"
      ]
      "cloud and devops",
      [
        "aws"; "google cloud platform"; "microsoft azure"; "docker"; "kubernetes"; "terraform"; "ansible"; "jenkins"
        "github actions"; "gitlab ci"; "circleci"; "cloudflare"; "vercel"; "netlify"; "linux"; "nginx"; "monitoring"
        "grafana"; "prometheus"; "datadog"; "ci/cd"; "infrastructure as code"; "site reliability"
      ]
      "data science and ml",
      [
        "machine learning"; "deep learning"; "natural language processing"; "computer vision"; "tensorflow"
        "pytorch"; "scikit-learn"; "pandas"; "numpy"; "matplotlib"; "jupyter"; "spark"; "hadoop"; "airflow"
        "mlflow"; "data pipeline"; "statistical analysis"; "a/b testing"; "regression"; "classification"
        "neural networks"; "transformers"; "large language models"; "generative ai"
      ]
      "mobile development",
      [
        "ios"; "android"; "react native"; "flutter"; "swift"; "kotlin"; "xcode"; "android studio"; "mobile ui"
        "app store"; "google play"; "push notifications"; "mobile testing"; "responsive design"
      ]
      "security",
      [
        "cybersecurity"; "penetration testing"; "vulnerability assessment"; "soc"; "siem"; "encryption"; "oauth"
        "jwt"; "ssl/tls"; "firewall"; "intrusion detection"; "incident response"; "compliance"; "gdpr"; "hipaa"
        "pci dss"; "iso 27001"; "owasp"; "security audit"
      ]
      "financial analysis",
      [
        "financial modeling"; "valuation"; "dcf analysis"; "comparable analysis"; "financial statements"
        "balance sheet"; "income statement"; "cash flow"; "budgeting"; "forecasting"; "variance analysis"
        "financial reporting"; "gaap"; "ifrs"; "bloomberg terminal"; "capital iq"; "factset"
      ]
      "investment banking",
      [
        "mergers and acquisitions"; "initial public offering"; "debt financing"; "equity financing"
        "leveraged buyout"; "pitch books"; "deal execution"; "due diligence"; "private equity"; "venture capital"
        "hedge fund"; "portfolio management"; "asset management"; "risk management"; "derivatives"
        "options pricing"
      ]
      "accounting",
      [
        "accounts payable"; "accounts receivable"; "general ledger"; "journal entries"; "reconciliation"
        "tax preparation"; "audit"; "internal controls"; "sarbanes-oxley"; "sox compliance"; "quickbooks"; "sap"
        "oracle financials"; "netsuite"; "cpa"; "cma"; "cost accounting"; "payroll"
      ]
      "clinical",
      [
        "patient care"; "clinical assessment"; "treatment planning"; "medication administration"; "vital signs"
        "phlebotomy"; "ehr"; "epic"; "cerner"; "meditech"; "hipaa compliance"; "infection control"; "patient safety"
        "bls"; "acls"; "pals"; "triage"; "nursing"; "physician"; "surgery"; "diagnostics"
      ]
      "pharmaceutical",
      [
        "clinical trials"; "drug development"; "regulatory affairs"; "fda submission"; "gmp"; "pharmacovigilance"
        "biostatistics"; "clinical data management"; "sas"; "medical writing"; "protocol development"; "irb"
        "phase i"; "phase ii"; "phase iii"; "nda"; "ind"
      ]
      "digital marketing",
      [
        "seo"; "sem"; "ppc"; "google ads"; "facebook ads"; "social media marketing"; "content marketing"
        "email marketing"; "marketing automation"; "hubspot"; "mailchimp"; "google analytics"; "google tag manager"
        "conversion rate optimization"; "landing page optimization"; "copywriting"; "content strategy"
        "brand strategy"
      ]
      "product marketing",
      [
        "go-to-market strategy"; "competitive analysis"; "market research"; "customer segmentation"; "positioning"
        "messaging"; "product launch"; "sales enablement"; "buyer persona"; "customer journey"; "demand generation"
        "lead generation"; "marketing qualified leads"
      ]
      "sales",
      [
        "business development"; "account management"; "lead generation"; "pipeline management"; "quota attainment"
        "cold calling"; "consultative selling"; "solution selling"; "saas sales"; "enterprise sales"; "inside sales"
        "field sales"; "salesforce"; "hubspot crm"; "negotiation"; "contract negotiation"; "territory management"
        "upselling"; "cross-selling"; "customer retention"
      ]
      "operations",
      [
        "supply chain management"; "logistics"; "procurement"; "inventory management"; "warehouse management"
        "lean manufacturing"; "six sigma"; "kaizen"; "process improvement"; "quality assurance"; "quality control"
        "vendor management"; "contract management"; "erp"; "sap"; "oracle"; "demand planning"; "capacity planning"
        "production scheduling"
      ]
      "human resources",
      [
        "recruiting"; "talent acquisition"; "interviewing"; "onboarding"; "employee relations"
        "performance management"; "compensation and benefits"; "payroll"; "hris"; "workday"; "bamboohr"
        "successfactors"; "diversity and inclusion"; "employee engagement"; "training and development"
        "organizational development"; "labor law"; "compliance"; "shrm-cp"; "phr"
      ]
      "legal",
      [
        "contract drafting"; "contract review"; "legal research"; "litigation"; "corporate law"
        "intellectual property"; "regulatory compliance"; "due diligence"; "legal writing"; "westlaw"; "lexisnexis"
        "case management"; "mediation"; "arbitration"; "discovery"; "gdpr"; "ccpa"; "data privacy"; "employment law"
      ]
      "education",
      [
        "curriculum development"; "lesson planning"; "instruction"; "classroom management"; "student assessment"
        "differentiated instruction"; "special education"; "iep"; "educational technology"
        "learning management system"; "blackboard"; "canvas"; "tutoring"; "mentoring"; "academic advising"
      ]
      "design",
      [
        "ui design"; "ux design"; "user research"; "wireframing"; "prototyping"; "figma"; "sketch"; "adobe xd"
        "adobe photoshop"; "adobe illustrator"; "adobe indesign"; "design systems"; "interaction design"
        "visual design"; "typography"; "color theory"; "usability testing"; "information architecture"; "user flow"
        "persona development"
      ]
    ]
