"use client";

import { useEffect, useRef, useState } from "react";
import { Search } from "lucide-react";

import { buscarProductos } from "@/lib/api";
import { formatearMoneda } from "@/lib/money";
import type { Producto } from "@/lib/types";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Badge } from "@/components/ui/badge";
import {
  Card,
  CardContent,
  CardDescription,
  CardHeader,
  CardTitle,
} from "@/components/ui/card";

export function BuscadorProductos() {
  const [termino, setTermino] = useState("");
  const [resultados, setResultados] = useState<Producto[]>([]);
  const [buscado, setBuscado] = useState(false);
  const [cargando, setCargando] = useState(false);
  const [error, setError] = useState("");

  // Identifica la ultima busqueda realizada.
  const busquedaActual = useRef(0);

  // Busqueda mientras se escribe con debounce.
  useEffect(() => {
    if (!termino) {
      setResultados([]);
      setBuscado(false);
      setError("");
      return;
    }

    const idBusqueda = ++busquedaActual.current;

    const timeout = setTimeout(async () => {
      setCargando(true);
      setError("");

      try {
        const productos = await buscarProductos(termino);

        // Ignora respuestas de busquedas anteriores.
        if (idBusqueda !== busquedaActual.current) {
          return;
        }

        setResultados(productos);
        setBuscado(true);
      } catch {
        if (idBusqueda !== busquedaActual.current) {
          return;
        }

        setResultados([]);
        setBuscado(true);
        setError(
          "No fue posible obtener los productos. Verifique la conexion con la API."
        );
      } finally {
        if (idBusqueda === busquedaActual.current) {
          setCargando(false);
        }
      }
    }, 300);

    return () => clearTimeout(timeout);
  }, [termino]);

  async function ejecutarBusqueda() {
    const idBusqueda = ++busquedaActual.current;

    setCargando(true);
    setError("");

    try {
      const productos = await buscarProductos(termino);

      if (idBusqueda !== busquedaActual.current) {
        return;
      }

      setResultados(productos);
      setBuscado(true);
    } catch {
      if (idBusqueda !== busquedaActual.current) {
        return;
      }

      setResultados([]);
      setBuscado(true);
      setError(
        "No fue posible obtener los productos. Verifique la conexion con la API."
      );
    } finally {
      if (idBusqueda === busquedaActual.current) {
        setCargando(false);
      }
    }
  }

  return (
    <Card>
      <CardHeader>
        <CardTitle>Buscador de catalogo</CardTitle>
        <CardDescription>
          Busca productos por nombre, igual que el catalogo publico de la tienda.
        </CardDescription>
      </CardHeader>

      <CardContent className="space-y-6">
        <div className="flex gap-2">
          <Input
            placeholder="Ej. mouse, teclado, monitor..."
            value={termino}
            onChange={(e) => setTermino(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === "Enter") {
                ejecutarBusqueda();
              }
            }}
          />

          <Button onClick={ejecutarBusqueda} disabled={cargando}>
            <Search className="h-4 w-4" />
          </Button>
        </div>

        {error && (
          <p className="text-sm text-red-600">
            {error}
          </p>
        )}

        {buscado && !error && (
          <div className="space-y-4">
            <p className="text-sm text-muted-foreground">
              Resultados para <strong>{termino}</strong> — {resultados.length} producto(s).
            </p>

            <div className="grid gap-3 sm:grid-cols-2">
              {resultados.map((p) => (
                <div
                  key={p.Id}
                  className="flex items-center justify-between rounded-lg border p-4"
                >
                  <div className="space-y-1">
                    <p className="font-medium">
                      {p.Nombre}
                    </p>

                    <p className="text-sm text-muted-foreground">
                      {formatearMoneda(p.Precio)}
                    </p>
                  </div>

                  {/* <Badge variant={p.Stock > 0 ? "success" : "warning"}>
                    {p.Stock} en stock
                  </Badge> */}
                  <Badge
  variant={
    p.Stock > 5
      ? "success"
      : p.Stock > 0
      ? "warning"
      : "destructive"
  }
>
  {p.Stock > 5
    ? `${p.Stock} en stock`
    : p.Stock > 0
    ? `${p.Stock} - Stock bajo`
    : "Sin stock"}
</Badge>
                </div>
              ))}
            </div>

            {resultados.length === 0 && (
              <p className="text-sm text-muted-foreground">
                No se encontraron productos.
              </p>
            )}
          </div>
        )}
      </CardContent>
    </Card>
  );
}