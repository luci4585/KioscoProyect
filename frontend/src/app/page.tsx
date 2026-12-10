export default function Home() {
  return (
    <div className="flex min-h-[60vh] flex-col items-center justify-center px-4 text-center">
      <h1
        className="text-2xl sm:text-3xl mb-4 text-center"
        style={{
          fontFamily: "Georgia, 'Times New Roman', serif",
          fontStyle: "italic",
          color: "#000000",
        }}
      >
        Bienvenido al Sistema de Gestión: KioscoProyect
      </h1>
      <p
        className="text-base text-center"
        style={{
          fontFamily: "'Times New Roman', Times, serif",
          color: "#000000",
        }}
      >
        Seleccioná una opción del menú lateral para comenzar.
      </p>
    </div>
  );
}
