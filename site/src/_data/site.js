const name = ["Mario", "Sanoguera", "de Lorenzo"];

export default {
  name,
  title: name.join(" "),
  url: "https://sanogueralorenzo.github.io",
  description:
    "Personal site for Mario Sanoguera de Lorenzo: software, products, and independent work.",
  image: "/share-image.png",
  imageAlt: "A minimal black portrait mark on a warm white background.",
  profile: {
    image: "/assets/images/mario-light-theme.png",
    darkImage: "/assets/images/mario-dark-theme.png",
    imageAlt: "Black and white side portrait of Mario Sanoguera de Lorenzo",
  },
  intro: [
    "I’m a software engineer. I build things for whatever platform I happen to be using, which these days means Android, macOS, and the web.",
    "Most of the things you’ll find here are things I wanted for myself. Some of them you might find useful too.",
    "Lately I’ve been spending a lot of time building tools around AI. I want to make it as easy as possible for people to use it in whatever they’re already doing, ideally without having to become experts in yet another thing.",
  ],
  projects: [
    {
      name: "Voice",
      path: "voice",
      mark: "M1 11h4v10H1zm6-5h4v20H7zm6-5h4v30h-4zm6 7h4v16h-4zm6 4h4v8h-4z",
      description: "On-device dictation",
    },
    {
      name: "Clipboard",
      path: "clipboard",
      mark: "M1 1h22v6H7v16H1zM10 10h21v21H10z",
      description: "Encrypted clipboard history",
    },
    {
      name: "Boats ’n’ Beasts",
      path: "boats-n-beasts",
      mark: "M0 22 16 1v21Zm19 0V8l12 14ZM0 25h32l-5 6H5Z",
      description: "Pirate sailing game",
    },
    {
      name: "Agent",
      path: "agent",
      mark: "M1 7l4-4 13 13L5 29l-4-4 9-9Zm15 16h15v6H16z",
      description: "Local AI assistant",
    },
    {
      name: "Agent Bridge",
      path: "agent-bridge",
      mark: "M1 28V16a15 15 0 0 1 30 0v12h-6V16a9 9 0 0 0-18 0v12Zm9 0V16a6 6 0 0 1 12 0v12h-4V16a2 2 0 0 0-4 0v12Z",
      description: "Agents in Slack and GitHub",
    },
    {
      name: "Air",
      path: "air",
      mark: "M11 1h10v30H11ZM6 6l3 3a10 10 0 0 0 0 14l-3 3A14 14 0 0 1 6 6Zm20 0-3 3a10 10 0 0 1 0 14l3 3a14 14 0 0 0 0-20Z",
      description: "Fitbit Air vibration alerts",
    },
    {
      name: "Browser",
      path: "browser",
      mark: "M1 14A15 15 0 0 1 11 2Q8 7 8 14Zm10 0Q11 6 16 1q5 5 5 13Zm13 0q0-7-3-12a15 15 0 0 1 10 12ZM1 18h7q0 7 3 12A15 15 0 0 1 1 18Zm10 0h10q0 8-5 13-5-5-5-13Zm13 0h7a15 15 0 0 1-10 12q3-5 3-12Z",
      description: "Native macOS browser",
    },
    {
      name: "Overlay",
      path: "overlay",
      mark: "M16 1 32 10 16 19 0 10ZM0 16l16 9 16-9v6l-16 9L0 22Z",
      description: "Android background audio",
    },
  ],
  links: [
    {
      url: "https://docs.google.com/document/d/1EPTrdfhl943lO1M98AZua6YlP5cUxEex3BngMLOuMKA/",
      label: "CV",
    },
    {
      url: "https://calendly.com/sanogueralorenzo/chat-with-mario",
      label: "Chat",
    },
    {
      url: "https://github.com/sanogueralorenzo/",
      label: "GitHub",
    },
    {
      url: "https://www.linkedin.com/in/mario-sanoguera-de-lorenzo-b7b392103/",
      label: "LinkedIn",
    },
  ],
};
