const name = ["Mario", "Sanoguera", "de Lorenzo"];

function portrait(theme) {
  return [320, 640, 960, 1254]
    .map(width => `/assets/images/mario-${theme}-${width}.webp ${width}w`)
    .join(", ");
}

export default {
  name,
  title: name.join(" "),
  url: "https://sanogueralorenzo.github.io",
  description:
    "I’m Mario, a software engineer building things for Android, macOS, and the web. Lately I’ve been making AI tools easier to use in everyday work.",
  image: "/mario-sanoguera-de-lorenzo.png",
  imageAlt: "Mario Sanoguera de Lorenzo beside his black and white portrait.",
  profile: {
    light: portrait("light"),
    dark: portrait("dark"),
    sizes: "(max-width: 680px) min(58vw - 25.52px, 52.2vw, 260px), min(max(36vw, 40vw - 38.4px), 440px)",
    imageAlt: "Black and white side portrait of Mario Sanoguera de Lorenzo",
  },
  intro: [
    "I’m a software engineer. I build things for the platforms I use, mostly Android, macOS, and the web.",
    "Most of these projects started as things I wanted for myself. You might find a few useful too.",
    "Lately I’ve been building AI tools that fit into the way you already work. You shouldn’t have to become an expert in yet another thing.",
  ],
  projects: [
    {
      name: "Voice",
      path: "voice",
      mark: "M4 12v8M10 7v18M16 2v28M22 9v14M28 12v8",
      description: "On-device dictation",
    },
    {
      name: "Clipboard",
      path: "clipboard",
      mark: "M19 7V3H3v16h4M12 12h17v17H12z",
      description: "Encrypted clipboard history",
    },
    {
      name: "Boats ’n’ Beasts",
      path: "boats-n-beasts",
      mark: "M14 3 4 18h10zM20 8v10h7zM2 24h28l-4 4H6z",
      description: "Pirate sailing game",
    },
    {
      name: "Agent",
      path: "agent",
      mark: "M4 5 15 16 4 27M16 26h14",
      description: "Local AI assistant",
    },
    {
      name: "Agent Bridge",
      path: "agent-bridge",
      mark: "M3 28V16a13 13 0 0 1 26 0v12M10 28V16a6 6 0 0 1 12 0v12",
      description: "Agents in Slack and GitHub",
    },
    {
      name: "Air",
      path: "air",
      mark: "M12 5h8v22h-8zM6 8a13 13 0 0 0 0 16M26 8a13 13 0 0 1 0 16",
      description: "Fitbit Air vibration alerts",
    },
    {
      name: "Browser",
      path: "browser",
      mark: "M3 16a13 13 0 1 0 26 0 13 13 0 1 0-26 0h26M16 3Q4 16 16 29 28 16 16 3Z",
      description: "Native macOS browser",
    },
    {
      name: "Overlay",
      path: "overlay",
      mark: "M16 3 2 11l14 8 14-8zM2 21l14 8 14-8",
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
